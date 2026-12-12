"""Lightweight FastAPI + Uvicorn bridge for local IndexTTS-2 inference.

Exposes an OpenAI-compatible speech synthesis endpoint with IndexTTS-2 emotion
extensions for PocketTavern and local clients, with FP16 support, single-GPU
serial locking, strict voice ID validation, and temporary file cleanup.
"""

from __future__ import annotations

import argparse
import asyncio
import hmac
import inspect
import logging
import os
import re
import shutil
import subprocess
import sys
import tempfile
import threading
import time
from collections import OrderedDict
from contextlib import asynccontextmanager
from dataclasses import dataclass, field
from pathlib import Path
from typing import Any, Callable, Optional

from fastapi import FastAPI, Request
from fastapi.exceptions import RequestValidationError
from fastapi.responses import JSONResponse, Response
from pydantic import BaseModel, Field
from starlette.exceptions import HTTPException as StarletteHTTPException

ALLOWED_VOICE_EXTENSIONS = {".wav", ".mp3", ".flac", ".ogg"}

logging.basicConfig(
    level=logging.INFO,
    format="%(asctime)s [%(levelname)s] %(message)s",
    datefmt="%H:%M:%S",
)
logger = logging.getLogger("indextts_bridge")


class ApiError(Exception):
    def __init__(self, status_code: int, code: str, message: str) -> None:
        super().__init__(message)
        self.status_code = status_code
        self.code = code
        self.message = message


def error_response(status_code: int, code: str, message: str) -> JSONResponse:
    return JSONResponse(
        status_code=status_code,
        content={"error": {"message": message, "code": code}},
    )


@dataclass
class BridgeConfig:
    project_dir: Path
    voices_dir: Path
    model_dir: Optional[Path] = None
    cfg_path: Optional[Path] = None
    fp16: bool = True
    accel: bool = True
    torch_compile: bool = False
    warmup: bool = True
    low_vram: bool = True
    api_key: str = ""
    host: str = "0.0.0.0"
    port: int = 10080

    def resolved_model_dir(self) -> Path:
        return self.model_dir if self.model_dir is not None else self.project_dir / "checkpoints"

    def resolved_cfg_path(self) -> Path:
        return self.cfg_path if self.cfg_path is not None else self.resolved_model_dir() / "config.yaml"


@dataclass
class VoiceEntry:
    id: str
    name: str
    filename: str
    path: Path


@dataclass
class EngineState:
    status: str = "loading"  # "loading" | "ok" | "error"
    ready: bool = False
    device: str = "cpu"
    fp16: bool = True
    engine: Any = None
    error: Optional[str] = None
    infer_lock: asyncio.Lock = field(default_factory=asyncio.Lock)


class SpeechRequest(BaseModel):
    model: str = "indextts-2"
    input: str
    voice: str
    response_format: str = "wav"
    speed: float = 1.0
    emo_text: Optional[str] = None
    emo_alpha: float = Field(default=0.6)


def scan_voices(voices_dir: Path) -> list[VoiceEntry]:
    """Scan configured voices directory for supported audio files, ignoring hidden files."""
    if not voices_dir.exists() or not voices_dir.is_dir():
        return []

    root = voices_dir.resolve()
    entries: list[VoiceEntry] = []
    seen_ids: set[str] = set()

    try:
        children = sorted(voices_dir.iterdir(), key=lambda p: p.name.lower())
    except OSError as exc:
        logger.warning("无法读取音色目录 %s: %s", voices_dir, exc)
        return []

    for child in children:
        if child.name.startswith("."):
            continue
        if not child.is_file():
            continue
        if child.suffix.lower() not in ALLOWED_VOICE_EXTENSIONS:
            continue
        try:
            resolved = child.resolve()
            resolved.relative_to(root)
        except (OSError, ValueError):
            continue
        voice_id = child.stem
        if not voice_id or voice_id in seen_ids:
            continue
        seen_ids.add(voice_id)
        entries.append(
            VoiceEntry(
                id=voice_id,
                name=voice_id,
                filename=child.name,
                path=resolved,
            )
        )
    return entries


def resolve_voice_path(voices_dir: Path, voice_id: str) -> Optional[Path]:
    """Strictly resolve a voice ID against scanned files to prevent path traversal."""
    if not voice_id or "/" in voice_id or "\\" in voice_id or ".." in voice_id:
        return None
    for entry in scan_voices(voices_dir):
        if entry.id == voice_id:
            return entry.path
    return None


def _try_clear_cuda_cache() -> None:
    try:
        import torch  # type: ignore

        if torch.cuda.is_available():
            torch.cuda.empty_cache()
    except Exception:
        pass


def _cuda_vram_summary() -> str:
    try:
        import torch  # type: ignore

        if not torch.cuda.is_available():
            return ""
        alloc_gb = torch.cuda.memory_allocated() / (1024 ** 3)
        resv_gb = torch.cuda.memory_reserved() / (1024 ** 3)
        total_gb = torch.cuda.get_device_properties(0).total_memory / (1024 ** 3)
        return f"VRAM {alloc_gb:.2f}GB alloc / {resv_gb:.2f}GB resv / {total_gb:.1f}GB total"
    except Exception:
        return ""


def _detach_accelerate_hooks(model: Any) -> None:
    """Remove HuggingFace accelerate device_map hooks so .to('cpu') / .to('cuda') works cleanly."""
    try:
        from accelerate.hooks import remove_hook_from_module  # type: ignore

        remove_hook_from_module(model, recurse=True)
    except Exception:
        pass
    if hasattr(model, "hf_device_map"):
        try:
            delattr(model, "hf_device_map")
        except Exception:
            pass


def optimize_engine_vram(engine: Any, device: str) -> dict[str, bool]:
    """Reduce resident VRAM on consumer GPUs (e.g. 8-12GB) without affecting audio quality.

    - Offloads `semantic_model` (w2v-bert-2.0, ~2.2GB FP32) to CPU; it is only invoked when
      switching reference voices (cached per voice afterwards).
    - Adds an in-memory LRU cache to `qwen_emo.inference` and offloads `qwen_emo.model`
      (~1.1GB FP16) to CPU between cache misses.
    """
    applied = {"semantic_offload": False, "qwen_emo_cache": False, "qwen_emo_offload": False}
    if device != "cuda":
        return applied

    try:
        import torch  # type: ignore
    except Exception:
        return applied

    # 1. Offload semantic_model (w2v-bert-2.0) to CPU and wrap get_emb
    semantic_model = getattr(engine, "semantic_model", None)
    if (
        semantic_model is not None
        and hasattr(semantic_model, "to")
        and hasattr(engine, "get_emb")
        and hasattr(engine, "semantic_mean")
        and hasattr(engine, "semantic_std")
    ):
        try:
            semantic_model.to("cpu")

            def _cpu_get_emb(input_features: Any, attention_mask: Any) -> Any:
                target_device = getattr(input_features, "device", getattr(engine, "device", "cuda:0"))
                with torch.no_grad():
                    vq_emb = semantic_model(
                        input_features=input_features.to("cpu"),
                        attention_mask=attention_mask.to("cpu"),
                        output_hidden_states=True,
                    )
                    feat = vq_emb.hidden_states[17].to(target_device)
                    return (feat - engine.semantic_mean) / engine.semantic_std

            engine.get_emb = _cpu_get_emb
            applied["semantic_offload"] = True
        except Exception as exc:
            logger.warning("semantic_model CPU offload 跳过：%s", exc)

    # 2. Cache QwenEmotion outputs and offload qwen_emo.model to CPU between misses
    qwen_emo = getattr(engine, "qwen_emo", None)
    if qwen_emo is not None and callable(getattr(qwen_emo, "inference", None)):
        orig_inference = qwen_emo.inference
        emo_model = getattr(qwen_emo, "model", None)
        target_gpu = getattr(engine, "device", "cuda:0")
        can_offload_emo = False
        if emo_model is not None and hasattr(emo_model, "to"):
            try:
                _detach_accelerate_hooks(emo_model)
                emo_model.to("cpu")
                can_offload_emo = True
                applied["qwen_emo_offload"] = True
            except Exception as exc:
                logger.warning("qwen_emo CPU offload 跳过：%s", exc)

        emo_cache: OrderedDict[str, dict[str, float]] = OrderedDict()
        max_cache_entries = 256

        def _cached_emo_inference(text_input: str) -> dict[str, float]:
            key = text_input.strip() if isinstance(text_input, str) else str(text_input)
            cached = emo_cache.get(key)
            if cached is not None:
                emo_cache.move_to_end(key)
                return dict(cached)
            if can_offload_emo and emo_model is not None:
                try:
                    emo_model.to(target_gpu)
                    result = orig_inference(text_input)
                finally:
                    try:
                        emo_model.to("cpu")
                        _try_clear_cuda_cache()
                    except Exception:
                        pass
            else:
                result = orig_inference(text_input)
            if isinstance(result, dict):
                emo_cache[key] = dict(result)
                if len(emo_cache) > max_cache_entries:
                    emo_cache.popitem(last=False)
            return result

        qwen_emo.inference = _cached_emo_inference
        applied["qwen_emo_cache"] = True

    _try_clear_cuda_cache()
    if any(applied.values()):
        vram = _cuda_vram_summary()
        logger.info(
            "显存优化已启用 (semantic_offload=%s, qwen_emo_offload=%s, qwen_emo_cache=%s)%s",
            applied["semantic_offload"],
            applied["qwen_emo_offload"],
            applied["qwen_emo_cache"],
            f" | {vram}" if vram else "",
        )
    return applied


def _detect_is_v25(cfg_path: Path) -> bool:
    try:
        text = cfg_path.read_text(encoding="utf-8", errors="ignore")
        return bool(re.search(r"^\s*version\s*:\s*['\"]?2\.5\b", text, re.MULTILINE))
    except OSError:
        return False


def _detect_language(text: str) -> str:
    # Hiragana / Katakana -> Japanese; CJK -> Chinese; otherwise English
    if re.search(r"[\u3040-\u30ff]", text):
        return "ja"
    if re.search(r"[\u4e00-\u9fff]", text):
        return "zh"
    return "en"


def load_indextts2_engine(config: BridgeConfig) -> tuple[Any, str, bool]:
    """Load the local IndexTTS-2 / 2.5 model from project_dir without bundling weights."""
    project_dir = config.project_dir.resolve()
    model_dir = config.resolved_model_dir().resolve()
    cfg_path = config.resolved_cfg_path().resolve()

    if not project_dir.is_dir():
        raise RuntimeError(f"IndexTTS-2 项目目录不存在：{project_dir}")
    if not cfg_path.is_file():
        raise RuntimeError(f"未找到模型配置文件：{cfg_path}")

    project_str = str(project_dir)
    if project_str not in sys.path:
        sys.path.insert(0, project_str)

    device = "cpu"
    try:
        import torch  # type: ignore

        if torch.cuda.is_available():
            device = "cuda"
    except Exception as exc:
        raise RuntimeError(f"无法导入 PyTorch：{exc}") from exc

    is_v25 = _detect_is_v25(cfg_path)
    actual_fp16 = bool(config.fp16 and device == "cuda")
    actual_accel = False
    if config.accel and device == "cuda":
        try:
            import flash_attn  # type: ignore  # noqa: F401
            actual_accel = True
        except Exception:
            logger.info("未检测到 flash_attn，GPT 加速引擎自动回退为标准模式。")

    actual_compile = False
    if config.torch_compile and device == "cuda":
        try:
            import triton  # type: ignore  # noqa: F401
            actual_compile = True
        except Exception:
            logger.info("未检测到 triton，s2mel torch.compile 自动回退为标准模式。")

    model_label = "IndexTTS-2.5" if is_v25 else "IndexTTS-2"
    logger.info(
        "正在加载 %s 模型 (device=%s, half=%s, accel=%s, torch_compile=%s, model_dir=%s)...",
        model_label,
        device,
        actual_fp16,
        actual_accel,
        actual_compile,
        model_dir,
    )

    try:
        if is_v25:
            from indextts.infer_v2_5 import IndexTTS2  # type: ignore
        else:
            from indextts.infer_v2 import IndexTTS2  # type: ignore
    except Exception as exc:
        raise RuntimeError(f"无法导入 {model_label} 推理类：{exc}") from exc

    init_kwargs: dict[str, Any] = {
        "cfg_path": str(cfg_path),
        "model_dir": str(model_dir),
        "use_fp16": actual_fp16,
        "use_bf16": actual_fp16,
        "use_cuda_kernel": False,
        "use_deepspeed": False,
        "use_accel": actual_accel,
        "use_torch_compile": actual_compile,
        "use_qwen_emo": True,
    }
    try:
        sig = inspect.signature(IndexTTS2.__init__)
        has_var_kw = any(p.kind == inspect.Parameter.VAR_KEYWORD for p in sig.parameters.values())
        if not has_var_kw:
            init_kwargs = {k: v for k, v in init_kwargs.items() if k in sig.parameters}
    except (TypeError, ValueError):
        pass

    engine = IndexTTS2(**init_kwargs)
    logger.info("IndexTTS-2 模型加载完成。")
    if config.low_vram and device == "cuda":
        optimize_engine_vram(engine, device)
    if config.warmup and device == "cuda":
        voices = scan_voices(config.voices_dir)
        if voices:
            logger.info("正在执行首次静默预热（参考音色：%s）…", voices[0].id)
            try:
                with tempfile.TemporaryDirectory(prefix="indextts_warmup_") as tmp_dir:
                    _call_engine_infer(
                        engine=engine,
                        voice_path=voices[0].path,
                        text="你好。",
                        output_path=Path(tmp_dir) / "warmup.wav",
                        emo_text=None,
                        emo_alpha=0.6,
                    )
                _try_clear_cuda_cache()
                vram = _cuda_vram_summary()
                logger.info("首次静默预热完成，已进入高速推理状态。%s", f"({vram})" if vram else "")
            except Exception as exc:
                logger.warning("静默预热跳过（不影响正常使用）：%s", exc)
    return engine, device, actual_fp16


def _call_engine_infer(
    engine: Any,
    voice_path: Path,
    text: str,
    output_path: Path,
    emo_text: Optional[str],
    emo_alpha: float,
    speed: float = 1.0,
) -> None:
    cleaned_emo = emo_text.strip() if emo_text else ""
    use_emo = len(cleaned_emo) > 0
    duration_factor = round(max(0.5, min(2.0, 1.0 / max(0.25, speed))), 3)

    kwargs: dict[str, Any] = {
        "spk_audio_prompt": str(voice_path),
        "text": text,
        "output_path": str(output_path),
        "lang": _detect_language(text),
        "duration_factor": duration_factor,
        "use_emo_text": use_emo,
        "verbose": False,
    }
    if use_emo:
        kwargs["emo_text"] = cleaned_emo
        kwargs["emo_alpha"] = emo_alpha

    try:
        sig = inspect.signature(engine.infer)
        has_var_kw = any(p.kind == inspect.Parameter.VAR_KEYWORD for p in sig.parameters.values())
        if not has_var_kw:
            kwargs = {k: v for k, v in kwargs.items() if k in sig.parameters}
        else:
            # Even with **generation_kwargs, only pass v2.5-specific params if explicitly declared
            if "lang" not in sig.parameters:
                kwargs.pop("lang", None)
            if "duration_factor" not in sig.parameters:
                kwargs.pop("duration_factor", None)
    except (TypeError, ValueError):
        pass

    engine.infer(**kwargs)


def _synthesize_sync(
    engine: Any,
    voice_path: Path,
    text: str,
    response_format: str,
    emo_text: Optional[str],
    emo_alpha: float,
    speed: float = 1.0,
) -> tuple[bytes, str]:
    started_at = time.perf_counter()
    with tempfile.TemporaryDirectory(prefix="indextts_") as tmp_dir:
        wav_path = Path(tmp_dir) / "output.wav"
        try:
            _call_engine_infer(
                engine=engine,
                voice_path=voice_path,
                text=text,
                output_path=wav_path,
                emo_text=emo_text,
                emo_alpha=emo_alpha,
                speed=speed,
            )
        except Exception as exc:
            _try_clear_cuda_cache()
            msg = str(exc)
            if "out of memory" in msg.lower():
                raise ApiError(503, "cuda_oom", f"显存不足（CUDA OOM）：{msg}") from exc
            raise ApiError(500, "synthesis_failed", f"语音合成失败：{msg}") from exc

        if not wav_path.is_file() or wav_path.stat().st_size == 0:
            raise ApiError(500, "empty_output", "语音合成未生成有效音频文件。")

        elapsed = time.perf_counter() - started_at
        vram = _cuda_vram_summary()
        logger.info(
            "语音合成完成：%.2fs | 字符=%d | 音色=%s%s",
            elapsed,
            len(text),
            voice_path.stem,
            f" | {vram}" if vram else "",
        )

        if response_format == "wav":
            return wav_path.read_bytes(), "audio/wav"

        ffmpeg = shutil.which("ffmpeg")
        if not ffmpeg:
            raise ApiError(
                400,
                "ffmpeg_not_found",
                "输出 mp3 需要系统 PATH 中安装 ffmpeg，或将 response_format 设为 wav。",
            )
        mp3_path = Path(tmp_dir) / "output.mp3"
        proc = subprocess.run(
            [ffmpeg, "-y", "-loglevel", "error", "-i", str(wav_path), "-codec:a", "libmp3lame", "-qscale:a", "2", str(mp3_path)],
            capture_output=True,
            text=True,
            check=False,
        )
        if proc.returncode != 0 or not mp3_path.is_file():
            detail = (proc.stderr or "").strip() or f"exit code {proc.returncode}"
            raise ApiError(500, "transcode_failed", f"MP3 转码失败：{detail}")
        return mp3_path.read_bytes(), "audio/mpeg"


def create_app(
    config: BridgeConfig,
    engine_loader: Optional[Callable[[BridgeConfig], tuple[Any, str, bool]]] = None,
) -> FastAPI:
    state = EngineState(status="loading", ready=False, device="cuda" if config.fp16 else "cpu", fp16=config.fp16)
    loader = engine_loader or load_indextts2_engine

    def _load_in_background() -> None:
        try:
            engine, device, actual_fp16 = loader(config)
            state.engine = engine
            state.device = device
            state.fp16 = actual_fp16
            state.status = "ok"
            state.ready = True
            state.error = None
        except Exception as exc:
            logger.exception("IndexTTS-2 模型加载失败：%s", exc)
            state.engine = None
            state.status = "error"
            state.ready = False
            state.error = str(exc)

    @asynccontextmanager
    async def lifespan(_app: FastAPI):
        config.voices_dir.mkdir(parents=True, exist_ok=True)
        thread = threading.Thread(target=_load_in_background, name="indextts-loader", daemon=True)
        thread.start()
        try:
            yield
        finally:
            state.engine = None
            state.ready = False
            _try_clear_cuda_cache()

    app = FastAPI(title="IndexTTS-2 Local Bridge", version="1.0.0", lifespan=lifespan)
    app.state.bridge_state = state
    app.state.bridge_config = config

    @app.middleware("http")
    async def bearer_auth_middleware(request: Request, call_next):
        api_key = config.api_key.strip()
        if api_key and request.url.path.startswith("/v1/"):
            auth_header = request.headers.get("authorization", "")
            prefix = "Bearer "
            if not auth_header.startswith(prefix):
                return error_response(401, "unauthorized", "缺少或无效的 Authorization: Bearer 密钥。")
            token = auth_header[len(prefix):].strip()
            if not hmac.compare_digest(token, api_key):
                return error_response(401, "unauthorized", "访问密钥不正确。")
        return await call_next(request)

    @app.exception_handler(ApiError)
    async def handle_api_error(_request: Request, exc: ApiError) -> JSONResponse:
        return error_response(exc.status_code, exc.code, exc.message)

    @app.exception_handler(RequestValidationError)
    async def handle_validation_error(_request: Request, exc: RequestValidationError) -> JSONResponse:
        return error_response(422, "validation_error", f"请求参数无效：{exc.errors()}")

    @app.exception_handler(StarletteHTTPException)
    async def handle_http_exception(_request: Request, exc: StarletteHTTPException) -> JSONResponse:
        return error_response(exc.status_code, "http_error", str(exc.detail))

    @app.exception_handler(Exception)
    async def handle_unexpected_error(_request: Request, exc: Exception) -> JSONResponse:
        logger.exception("未处理的请求异常：%s", exc)
        return error_response(500, "internal_error", f"服务内部错误：{exc}")

    @app.get("/health")
    async def health() -> dict[str, Any]:
        voices = scan_voices(config.voices_dir)
        payload: dict[str, Any] = {
            "status": state.status,
            "engine": "indextts-2",
            "ready": state.ready,
            "device": state.device,
            "fp16": state.fp16,
            "voices_count": len(voices),
        }
        if state.error:
            payload["error"] = state.error
        return payload

    @app.get("/v1/voices")
    async def list_voices() -> dict[str, Any]:
        voices = scan_voices(config.voices_dir)
        return {
            "voices": [
                {"id": entry.id, "name": entry.name, "filename": entry.filename}
                for entry in voices
            ]
        }

    @app.post("/v1/audio/speech")
    async def create_speech(req: SpeechRequest) -> Response:
        if not state.ready or state.engine is None:
            if state.status == "error":
                raise ApiError(503, "model_load_failed", f"模型加载失败：{state.error or '未知错误'}")
            raise ApiError(503, "model_loading", "IndexTTS-2 模型正在加载中，请稍后重试。")

        text = req.input.strip()
        if not text:
            raise ApiError(400, "invalid_input", "input 文本不能为空。")

        fmt = req.response_format.strip().lower()
        if fmt not in ("wav", "mp3"):
            raise ApiError(400, "unsupported_format", f"不支持的音频格式：{req.response_format}，仅支持 wav 或 mp3。")

        if not (0.0 <= req.emo_alpha <= 1.0):
            raise ApiError(400, "invalid_emo_alpha", "emo_alpha 必须在 0.0 到 1.0 之间。")

        if not (0.25 <= req.speed <= 4.0):
            raise ApiError(400, "invalid_speed", "speed 必须在 0.25 到 4.0 之间。")

        voice_path = resolve_voice_path(config.voices_dir, req.voice)
        if voice_path is None:
            raise ApiError(404, "voice_not_found", f"未找到合法音色：{req.voice}")

        async with state.infer_lock:
            audio_bytes, media_type = await asyncio.to_thread(
                _synthesize_sync,
                state.engine,
                voice_path,
                text,
                fmt,
                req.emo_text,
                req.emo_alpha,
                req.speed,
            )

        return Response(content=audio_bytes, media_type=media_type)

    return app


def parse_args(argv: Optional[list[str]] = None) -> BridgeConfig:
    parser = argparse.ArgumentParser(description="IndexTTS-2 local HTTP bridge for SillyTavernDesktop")
    parser.add_argument("--host", default="0.0.0.0", help="Bind host (default: 0.0.0.0)")
    parser.add_argument("--port", type=int, default=10080, help="Bind port (default: 10080)")
    parser.add_argument("--project-dir", required=True, help="Path to local IndexTTS-2 project directory")
    parser.add_argument("--model-dir", default=None, help="Path to checkpoints directory (default: <project-dir>/checkpoints)")
    parser.add_argument("--cfg-path", default=None, help="Path to config.yaml (default: <model-dir>/config.yaml)")
    parser.add_argument("--voices-dir", required=True, help="Directory containing reference voice audio files")
    parser.add_argument("--fp16", action=argparse.BooleanOptionalAction, default=True, help="Enable FP16 inference (default: enabled)")
    parser.add_argument("--accel", action=argparse.BooleanOptionalAction, default=True, help="Enable GPT2 flash-attn acceleration when available (default: enabled)")
    parser.add_argument("--torch-compile", action=argparse.BooleanOptionalAction, default=False, help="Enable s2mel torch.compile when triton is available (default: disabled on Windows to avoid per-length recompilation)")
    parser.add_argument("--warmup", action=argparse.BooleanOptionalAction, default=True, help="Run a short silent warmup after loading (default: enabled)")
    parser.add_argument("--low-vram", action=argparse.BooleanOptionalAction, default=True, help="Offload low-frequency submodules (w2v-bert, QwenEmotion) to CPU on CUDA to avoid WDDM shared-memory thrashing (default: enabled)")
    args = parser.parse_args(argv)

    return BridgeConfig(
        project_dir=Path(args.project_dir),
        voices_dir=Path(args.voices_dir),
        model_dir=Path(args.model_dir) if args.model_dir else None,
        cfg_path=Path(args.cfg_path) if args.cfg_path else None,
        fp16=bool(args.fp16),
        accel=bool(args.accel),
        torch_compile=bool(args.torch_compile),
        warmup=bool(args.warmup),
        low_vram=bool(args.low_vram),
        api_key=os.environ.get("INDEXTTS_API_KEY", ""),
        host=args.host,
        port=args.port,
    )


def main(argv: Optional[list[str]] = None) -> int:
    import uvicorn  # type: ignore

    config = parse_args(argv)
    logger.info(
        "启动 IndexTTS-2 桥接服务：%s:%d (fp16=%s, voices=%s)",
        config.host,
        config.port,
        config.fp16,
        config.voices_dir,
    )
    app = create_app(config)
    uvicorn.run(app, host=config.host, port=config.port, log_level="info")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
