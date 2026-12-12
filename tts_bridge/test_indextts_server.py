"""Unit tests for the IndexTTS-2 FastAPI bridge contract."""

from __future__ import annotations

import tempfile
import threading
import time
import unittest
from pathlib import Path

from fastapi.testclient import TestClient

from indextts_server import BridgeConfig, create_app, optimize_engine_vram, resolve_voice_path, scan_voices


class FakeIndexTTS2:
    def __init__(self, delay_sec: float = 0.0) -> None:
        self.delay_sec = delay_sec
        self.calls: list[dict] = []
        self.active = 0
        self.max_concurrent = 0
        self._lock = threading.Lock()

    def infer(
        self,
        spk_audio_prompt: str,
        text: str,
        output_path: str,
        lang: str = "zh",
        duration_factor: float = 1.0,
        use_emo_text: bool = False,
        emo_text: str | None = None,
        emo_alpha: float = 0.6,
        verbose: bool = False,
    ) -> None:
        with self._lock:
            self.active += 1
            self.max_concurrent = max(self.max_concurrent, self.active)
        try:
            if self.delay_sec > 0:
                time.sleep(self.delay_sec)
            self.calls.append(
                {
                    "spk_audio_prompt": spk_audio_prompt,
                    "text": text,
                    "lang": lang,
                    "duration_factor": duration_factor,
                    "use_emo_text": use_emo_text,
                    "emo_text": emo_text,
                    "emo_alpha": emo_alpha,
                }
            )
            # Minimal valid WAV header (44 bytes)
            Path(output_path).write_bytes(b"RIFF$\x00\x00\x00WAVEfmt " + b"\x00" * 28)
        finally:
            with self._lock:
                self.active -= 1


class IndexTtsBridgeTests(unittest.TestCase):
    def setUp(self) -> None:
        self.tmp = tempfile.TemporaryDirectory()
        self.root = Path(self.tmp.name)
        self.voices_dir = self.root / "voices"
        self.voices_dir.mkdir()
        (self.voices_dir / "角色A.wav").write_bytes(b"fake-wav")
        (self.voices_dir / "角色B.mp3").write_bytes(b"fake-mp3")
        (self.voices_dir / ".hidden.wav").write_bytes(b"ignored")
        (self.voices_dir / "notes.txt").write_text("ignored", encoding="utf-8")

    def tearDown(self) -> None:
        self.tmp.cleanup()

    def test_scan_voices_and_path_traversal_guard(self) -> None:
        voices = scan_voices(self.voices_dir)
        ids = [v.id for v in voices]
        self.assertEqual(ids, ["角色A", "角色B"])
        self.assertIsNotNone(resolve_voice_path(self.voices_dir, "角色A"))
        self.assertIsNone(resolve_voice_path(self.voices_dir, "../角色A"))
        self.assertIsNone(resolve_voice_path(self.voices_dir, "..\\角色A"))
        self.assertIsNone(resolve_voice_path(self.voices_dir, ".hidden"))

    def test_health_loading_then_ready_and_speech_contract(self) -> None:
        gate = threading.Event()
        fake = FakeIndexTTS2()

        def loader(_cfg: BridgeConfig):
            gate.wait(timeout=5)
            return fake, "cuda", True

        cfg = BridgeConfig(project_dir=self.root, voices_dir=self.voices_dir, fp16=True, api_key="secret123")
        app = create_app(cfg, engine_loader=loader)

        with TestClient(app) as client:
            # 1. Loading state
            r = client.get("/health")
            self.assertEqual(r.status_code, 200)
            body = r.json()
            self.assertEqual(body["status"], "loading")
            self.assertFalse(body["ready"])
            self.assertEqual(body["voices_count"], 2)

            # 2. Auth guard on /v1/*
            unauth = client.get("/v1/voices")
            self.assertEqual(unauth.status_code, 401)
            self.assertIn("error", unauth.json())

            headers = {"Authorization": "Bearer secret123"}
            voices_resp = client.get("/v1/voices", headers=headers)
            self.assertEqual(voices_resp.status_code, 200)
            self.assertEqual(len(voices_resp.json()["voices"]), 2)

            # 3. Speech while loading returns 503 standard error
            loading_resp = client.post(
                "/v1/audio/speech",
                headers=headers,
                json={"input": "你好", "voice": "角色A"},
            )
            self.assertEqual(loading_resp.status_code, 503)
            self.assertEqual(loading_resp.json()["error"]["code"], "model_loading")

            # 4. Release loader -> ready
            gate.set()
            for _ in range(50):
                if client.get("/health").json()["ready"]:
                    break
                time.sleep(0.02)

            ready_body = client.get("/health").json()
            self.assertEqual(ready_body["status"], "ok")
            self.assertTrue(ready_body["ready"])
            self.assertEqual(ready_body["device"], "cuda")
            self.assertTrue(ready_body["fp16"])

            # 5. Path traversal rejected
            bad_voice = client.post(
                "/v1/audio/speech",
                headers=headers,
                json={"input": "测试", "voice": "../角色A"},
            )
            self.assertEqual(bad_voice.status_code, 404)
            self.assertEqual(bad_voice.json()["error"]["code"], "voice_not_found")

            # 6. Valid synthesis with emotion parameters
            ok = client.post(
                "/v1/audio/speech",
                headers=headers,
                json={
                    "model": "indextts-2",
                    "input": "晚上好呀",
                    "voice": "角色A",
                    "response_format": "wav",
                    "emo_text": "轻声、带点笑意",
                    "emo_alpha": 0.65,
                },
            )
            self.assertEqual(ok.status_code, 200)
            self.assertEqual(ok.headers["content-type"], "audio/wav")
            self.assertTrue(ok.content.startswith(b"RIFF"))
            self.assertEqual(len(fake.calls), 1)
            self.assertTrue(fake.calls[0]["use_emo_text"])
            self.assertEqual(fake.calls[0]["emo_text"], "轻声、带点笑意")
            self.assertAlmostEqual(fake.calls[0]["emo_alpha"], 0.65)

            # 7. Synthesis without emotion text uses natural voice tone
            natural = client.post(
                "/v1/audio/speech",
                headers=headers,
                json={"input": "自然语气", "voice": "角色B"},
            )
            self.assertEqual(natural.status_code, 200)
            self.assertFalse(fake.calls[1]["use_emo_text"])

    def test_optimize_engine_vram_offloads_and_caches(self) -> None:
        class FakeTensor:
            def __init__(self, value: float, device: str = "cuda:0") -> None:
                self.value = value
                self.device = device

            def to(self, device: str) -> "FakeTensor":
                return FakeTensor(self.value, device=device)

            def __sub__(self, other: "FakeTensor") -> "FakeTensor":
                return FakeTensor(self.value - other.value, device=self.device)

            def __truediv__(self, other: "FakeTensor") -> "FakeTensor":
                return FakeTensor(self.value / other.value, device=self.device)

        class FakeSemanticOutput:
            def __init__(self, tensor: FakeTensor) -> None:
                self.hidden_states = [None] * 17 + [tensor]

        class FakeSemanticModel:
            def __init__(self) -> None:
                self.device = "cuda:0"
                self.seen_input_devices: list[str] = []

            def to(self, device: str) -> "FakeSemanticModel":
                self.device = device
                return self

            def __call__(self, input_features: FakeTensor, attention_mask: FakeTensor, output_hidden_states: bool = True):
                self.seen_input_devices.append(input_features.device)
                return FakeSemanticOutput(FakeTensor(input_features.value * 2.0, device=self.device))

        class FakeEmoModel:
            def __init__(self) -> None:
                self.device = "cuda:0"
                self.moves: list[str] = []

            def to(self, device: str) -> "FakeEmoModel":
                self.device = device
                self.moves.append(device)
                return self

        class FakeQwenEmo:
            def __init__(self) -> None:
                self.model = FakeEmoModel()
                self.calls: list[str] = []

            def inference(self, text: str) -> dict[str, float]:
                self.calls.append(text)
                return {"happy": 0.8, "calm": 0.2}

        class FakeEngine:
            def __init__(self) -> None:
                self.device = "cuda:0"
                self.semantic_model = FakeSemanticModel()
                self.semantic_mean = FakeTensor(2.0, device="cuda:0")
                self.semantic_std = FakeTensor(2.0, device="cuda:0")
                self.qwen_emo = FakeQwenEmo()

            def get_emb(self, input_features, attention_mask):
                raise AssertionError("original get_emb should be wrapped")

        engine = FakeEngine()
        applied = optimize_engine_vram(engine, "cuda")
        self.assertEqual(applied, {"semantic_offload": True, "qwen_emo_cache": True, "qwen_emo_offload": True})
        self.assertEqual(engine.semantic_model.device, "cpu")
        self.assertEqual(engine.qwen_emo.model.device, "cpu")

        # get_emb runs on CPU and returns tensor on original GPU device
        emb = engine.get_emb(FakeTensor(5.0, device="cuda:0"), FakeTensor(1.0, device="cuda:0"))
        self.assertEqual(engine.semantic_model.seen_input_devices, ["cpu"])
        self.assertEqual(emb.device, "cuda:0")
        self.assertAlmostEqual(emb.value, 4.0)

        # qwen_emo moves to GPU on cache miss, returns to CPU, and serves second call from cache
        first = engine.qwen_emo.inference("开心、轻快喜悦")
        second = engine.qwen_emo.inference("开心、轻快喜悦")
        self.assertEqual(first, {"happy": 0.8, "calm": 0.2})
        self.assertEqual(second, {"happy": 0.8, "calm": 0.2})
        self.assertEqual(len(engine.qwen_emo.calls), 1)
        self.assertEqual(engine.qwen_emo.model.device, "cpu")
        self.assertEqual(engine.qwen_emo.model.moves, ["cpu", "cuda:0", "cpu"])


if __name__ == "__main__":
    unittest.main()
