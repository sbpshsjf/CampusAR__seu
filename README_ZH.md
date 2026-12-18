<div align="center">

# CampusAR

**Progressive Landmark Exploration with LLM-Driven AR Guides**

影映东南 · 东南大学四牌楼校区

[![Project Page](https://img.shields.io/badge/Project%20Page-16466E?style=for-the-badge)](https://sbpshsjf.github.io/CampusAR__seu/) [![3D Demo](https://img.shields.io/badge/3D%20Demo-296193?style=for-the-badge)](https://sbpshsjf.github.io/CampusAR__seu/#model) [![PICO APK](https://img.shields.io/badge/PICO%20APK-B34D16?style=for-the-badge)](https://github.com/sbpshsjf/CampusAR__seu/releases/download/v48b-preview/CampusAR-v48b-PICO.apk) [![Study Tools](https://img.shields.io/badge/Study%20Tools-16466E?style=for-the-badge)](ResearchTools/README.md)

[📖 项目简介](#项目简介) · [⚙️ 系统架构](#系统架构) · [🎮 渐进式探索](#渐进式探索) · [🚀 快速开始](#快速开始)

[English](README.md) · 简体中文

</div>

## 项目简介

**CampusAR 让游客围绕眼前的地标自主提问。** 在东南大学四牌楼校区，游客戴上 PICO 头显，可以从地标讲解转向三维模型探索，也可以向大语言模型驱动的松鼠向导「叮东」追问感兴趣的细节。

<p align="center">
  <a href="docs/screenshots/campusar-teaser.jpg"><img src="docs/screenshots/campusar-teaser.jpg" width="100%" alt="左侧为头显与手柄，右侧为前工院模型和梅庵问答"></a><br>
  <strong>图 1.</strong> <em>校园实景与两处地标的头显视野。右上为前工院模型，右下为梅庵问答。</em>
</p>

## 系统架构

Unity 根据识别结果或手动选择加载地标内容。游客说出问题或点选问题卡后，系统将当前地标和本站对话作为上下文。启用检索增强生成（RAG）时，模型还会参考相关地标资料。

<p align="center">
  <a href="docs/screenshots/architecture.png"><img src="docs/screenshots/architecture.png" width="100%" alt="地标识别、导览、知识检索与语音服务的完整架构"></a><br>
  <strong>图 2.</strong> <em>蓝色表示导览流程，橙色表示从提问到语音回答的路径。</em>
</p>

[查看原尺寸架构图](docs/screenshots/architecture.png)

## 渐进式探索

游客可以在大门查看路线，在前工院查看建筑模型，或在梅庵从推荐问题开始对话。每次回答后，游客都可以继续追问或前往下一站。

<p align="center">
  <a href="docs/screenshots/campusar-interactions.jpg"><img src="docs/screenshots/campusar-interactions.jpg" width="100%" alt="大门路线、前工院模型、梅庵问题卡与向导回答，底部放大两处文字"></a><br>
  <strong>图 3.</strong> <em>梅庵的两个独立示例。左下问题卡询问梅庵琴派，右下回答介绍建筑的历史意义。</em>
</p>

<details>
<summary>查看实机原图与正面佩戴照</summary>

[路线](docs/screenshots/gate-route.jpg) · [模型](docs/screenshots/engineering-model.jpg) · [问题卡](docs/screenshots/meian-question.jpg) · [回答](docs/screenshots/meian-answer.jpg) · [侧面照](docs/screenshots/guide-side.jpg) · [正面照](docs/screenshots/guide-front.jpg)

</details>

## 快速开始

**网页体验**　打开[四站互动地图](https://sbpshsjf.github.io/CampusAR__seu/#tour)对比地标今昔，或在[前工院模型](https://sbpshsjf.github.io/CampusAR__seu/#model)中切换原楼与现楼。

**头显体验**　下载[PICO APK](https://github.com/sbpshsjf/CampusAR__seu/releases/download/v48b-preview/CampusAR-v48b-PICO.apk)（[v48b 预览版](https://github.com/sbpshsjf/CampusAR__seu/releases/tag/v48b-preview)，399 MB）。首次使用 PICO 4 Ultra Enterprise 时，建议断网启动，输入 `901` 手动选站。体验图 3 中的问答前，请先配置下方在线服务，再输入 `903` 并选择梅庵。

预览版保留了实验内网配置。自动识别会把相机画面发送给视觉服务，问答会把问题发送给所选后端。

<details>
<summary>如何安装到 PICO 头显？</summary>

如果已安装旧调试版，请先备份数据再卸载。预览版无法直接覆盖旧调试版。

开启头显的 USB 调试，连接已安装 ADB 的电脑，在安装包所在目录运行以下命令。

```sh
adb install CampusAR-v48b-PICO.apk
```

</details>

<details>
<summary>配置在线问答与识别</summary>

- `901` 仅讲解，`902` 开放自由问答，`903` 增加问题卡与追问提示。从 `904` 开始可手动选组。
- 在工程目录之外把 [DeepSeek 示例](Setup/qa_config.deepseek.example.json) 或 [RAGFlow 示例](Setup/qa_config.ragflow.example.json) 保存为 `qa_config.json`，填写自有服务参数。开启自动图像识别时，请配置支持图像输入的兼容端点和模型。工程提供 Unity 端客户端，RAGFlow 由使用者自行部署。
- 在 PICO 上启动应用一次后，将本地配置推到应用数据目录。退出并重新打开应用，让它重新读取配置。Unity 编辑器中可以通过 **SRTP → 问答 → 服务器地址…** 查看配置文件位置。

  ```sh
  adb push /path/to/qa_config.json /storage/emulated/0/Android/data/com.srtp.pico4/files/qa_config.json
  ```

- 使用 Vuforia 图像追踪时，在本地 Unity 工程的 Vuforia 配置里填入你自己的 App License Key。提交前清除实际 License Key 和问答配置。

</details>

<details>
<summary>从 Unity 源码构建 APK</summary>

1. 在 Unity Hub 安装 **Unity 2022.3.15f1c1**，同时安装 Android Build Support、Android SDK & NDK Tools、OpenJDK。安装 Git LFS 和 Python 3。

   ```sh
   git lfs install
   git clone https://github.com/sbpshsjf/CampusAR__seu.git
   cd CampusAR__seu
   git lfs pull
   ```

2. 解压 **PICO Unity Integration SDK 3.4.0**，取得根目录含 `package.json` 的完整 SDK。另备好 **Vuforia Engine 11.4.4** 的 Unity UPM 压缩包 `com.ptc.vuforia.engine-11.4.4.tgz`。[PICO SDK 3.4.0](https://github.com/Pico-Developer/PICO-Unity-Integration-SDK/releases/tag/release_3.4.0) · [Vuforia SDK](https://developer.vuforia.com/downloads/sdk)

   ```sh
   python Setup/install-unity-sdks.py --pico "path/to/extracted-PICO-SDK" --vuforia "path/to/com.ptc.vuforia.engine-11.4.4.tgz"
   ```

3. 下载离线中文语音识别与合成模型。

   ```sh
   python Setup/restore-assets.py --download-models --models-only
   ```

4. 用 Unity Hub 打开工程根目录。在 Unity 的 **Window → Package Manager → My Assets** 中导入下面两个免费的 Asset Store 素材包，保留默认路径。在命令行回到工程根目录，运行 `python Setup/restore-assets.py` 校验素材及 Unity GUID。 [Cartoon FX Remaster Free](https://assetstore.unity.com/packages/vfx/particles/cartoon-fx-remaster-free-109565) · [Supercyan Character Pack Free Sample](https://assetstore.unity.com/packages/3d/characters/humanoids/character-pack-free-sample-79870)

5. 打开 `Assets/srtp.unity`。使用 **File → Build Settings** 切换到 Android，然后选择 **SRTP → Build Pico Android APK**。生成的 APK 位于 `Builds/`。在开启 USB 调试的 PICO 头显上可以用 ADB 安装。

   ```sh
   adb install -r Builds/srtp_pico_xr_pxrloader_vst_alpha.apk
   ```

</details>

<details>
<summary>工程目录</summary>

| 路径 | 内容 |
|---|---|
| `Assets/Script/` | 导览、相机、识别、问答与 Unity 交互脚本 |
| `Assets/Tour/` | 导览 UI、角色和地点资源 |
| `Native/` | PICO 与 Vuforia 原生桥接源码 |
| `Packages/`、`ProjectSettings/` | Unity 依赖和工程设置 |
| `Setup/` | SDK 安装、资源校验与问答配置示例 |
| `ResearchTools/` | 可选的研究数据生成与离线分析工具 |

</details>

<details>
<summary>第三方许可</summary>

第三方组件适用各自的许可。仓库保留随组件提供的许可文件，SDK、受许可限制的 Asset Store 素材和语音模型按上面的步骤取得。Matcha 中文语音合成模型使用 Baker 数据集训练，上游标注该数据集限非商业使用。 [Sherpa-ONNX 语音合成模型](https://github.com/k2-fsa/sherpa-onnx/releases/tag/tts-models)

</details>

## 研究工具

[分析工具](ResearchTools/README.md)按地标汇总停留时间、提问来源和追问提示的使用情况。可用模拟日志在本地检查统计流程。

<details>
<summary>用 Python 3 验证分析流程</summary>

只需 Python 3，无需头显、Unity 或在线服务。在仓库根目录运行以下命令，用**模拟日志**验证分析流程。

```sh
cd ResearchTools
python3 -I make_demo_log.py demo-logs
python3 -I funnel_stats.py demo-logs --include-simulated --check
python3 -I test_funnel.py
```

预期输出为 8 个模拟会话、14 次地标访问，另有 1 个练习会话被排除。打开 `demo-logs/_funnel/summary.md` 查看汇总。以上数量仅用于核对脚本运行结果，不代表真实参与者样本量。

</details>

[引用软件](CITATION.cff) · [更新日志](CHANGELOG.md) · [问题与反馈](https://github.com/sbpshsjf/CampusAR__seu/issues)
