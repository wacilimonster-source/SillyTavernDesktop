"""Unit tests for the IndexTTS-2 FastAPI bridge contract."""

from __future__ import annotations

import tempfile
import threading
import time
import unittest
from pathlib import Path

from fastapi.testclient import TestClient

from indextts_server import BridgeConfig, create_app, resolve_voice_path, scan_voices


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


if __name__ == "__main__":
    unittest.main()
