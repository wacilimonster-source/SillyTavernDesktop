# IndexTTS-2 本地语音服务配置指南

`tts_bridge/indextts_server.py` 是 SillyTavern 托盘管理器内置的轻量 FastAPI 桥接脚本，用于将本机已部署的 **IndexTTS-2** 包装为兼容 OpenAI `/v1/audio/speech`（含情绪扩展）的 HTTP 服务，供局域网内的 **PocketTavern** 手机端与本机应用调用。

> 模型权重**不会**打包进本项目；托盘默认**不自动启动** TTS 服务，方便打游戏时保持关闭以完全释放 12GB 显存。

---

## 1. 准备 IndexTTS-2 环境与模型权重

1. 克隆并安装官方 IndexTTS-2 仓库（以 `uv` 或 `venv`/`conda` 为例）：
   ```powershell
   git clone https://github.com/index-tts/index-tts.git D:\AI\index-tts
   cd D:\AI\index-tts
   ```
   按官方 README 安装 PyTorch（CUDA 版）及 IndexTTS-2 依赖。

2. 在同一个 Python 环境中安装桥接依赖：
   ```powershell
   # 将下面路径替换为你实际的 venv / conda / uv 环境中的 python.exe
   D:\AI\index-tts\.venv\Scripts\python.exe -m pip install -r tts_bridge\requirements.txt
   ```
   > 如需 `response_format: "mp3"`，请确保系统 `PATH` 中已安装 `ffmpeg`；默认 `wav` 无需额外依赖。

3. 下载 IndexTTS-2 模型权重并放置到项目目录下的 `checkpoints/` 文件夹：
   ```text
   D:\AI\index-tts\
   ├── indextts\
   └── checkpoints\
       ├── config.yaml      # 必须存在
       └── ...（模型权重文件）
   ```

---

## 2. 准备角色参考音色

默认音色目录为 `%LOCALAPPDATA%\SillyTavernTray\voices`（可在「设置 → IndexTTS-2 语音服务」中修改，或点击主界面卡片上的 **音色目录** 按钮直接打开）。

- 将 3–15 秒清晰人声参考音频放入该目录，支持 `.wav`、`.mp3`、`.flac`、`.ogg`（忽略 `.` 开头的隐藏文件）。
- **文件名（去除后缀）即为音色 ID**，例如放入 `角色A.wav`，接口中即以 `voice: "角色A"` 调用。

---

## 3. 在托盘管理器中配置并启动

1. 点击主窗口右上角 **设置** → **IndexTTS-2 语音服务**：
   - **IndexTTS-2 项目目录**：填写 `D:\AI\index-tts`（包含 `checkpoints\config.yaml`）。
   - **Python 可执行文件**：选择对应环境中的 `python.exe`（支持 venv / conda / uv）。
   - **音色参考目录**：默认即可，或指向自定义 `voices/` 目录。
   - **监听端口**：默认 `10080`；**允许局域网访问** 默认开启；**FP16** 默认开启（推荐 12GB 显存保持开启）；**随托盘自动启动** 默认关闭。
   - **访问密钥（可选）**：填写后所有 `/v1/*` 接口强制校验 `Authorization: Bearer <token>`；留空则免密放行。
2. 回到主界面（或右键托盘菜单），点击 **启动 TTS**。
3. 待状态从「模型加载中…」变为「已就绪」后，点击 **复制地址**（如 `http://192.168.x.x:10080`）填入手机端 PocketTavern 即可。
   - 局域网无法连接时，请检查 Windows 防火墙是否放行所配置的端口（默认 `10080/TCP`）。

---

## 4. HTTP 接口契约

- `GET /health`：健康探测（加载期间返回 `"status": "loading", "ready": false`，就绪后 `"status": "ok", "ready": true`）。
- `GET /v1/voices`：扫描音色目录并返回 `{"voices": [{"id": "...", "name": "...", "filename": "..."}]}`。
- `POST /v1/audio/speech`：
  ```json
  {
    "model": "indextts-2",
    "input": "要合成的中文台词文本",
    "voice": "角色A",
    "response_format": "wav",
    "speed": 1.0,
    "emo_text": "轻声、带点笑意",
    "emo_alpha": 0.6
  }
  ```
  所有失败请求均返回标准错误 JSON：`{"error": {"message": "...", "code": "..."}}`。服务内部对单卡推理加串行锁，防止并发分句预取导致显存溢出。
