<div align="center">

# CampusAR

**Progressive Landmark Exploration with LLM-Driven AR Guides**

影映东南 · 东南大学四牌楼校区

[![Project Page](https://img.shields.io/badge/Project%20Page-16466E?style=for-the-badge)](https://sbpshsjf.github.io/CampusAR__seu/) [![3D Demo](https://img.shields.io/badge/3D%20Demo-296193?style=for-the-badge)](https://sbpshsjf.github.io/CampusAR__seu/#model) [![PICO APK](https://img.shields.io/badge/PICO%20APK-B34D16?style=for-the-badge)](https://github.com/sbpshsjf/CampusAR__seu/releases/download/v48b-preview/CampusAR-v48b-PICO.apk) [![Study Tools](https://img.shields.io/badge/Study%20Tools-16466E?style=for-the-badge)](ResearchTools/README.md)

[📖 项目简介](#项目简介) · [⚙️ 系统架构](#系统架构) · [🎮 实机演示](#实机演示) · [🚀 快速开始](#快速开始)

[English](README.md) · 简体中文

</div>

## 项目简介

预录讲解能介绍一座建筑的历史，却很难回应游客在现场产生的问题。**CampusAR** 是一套面向 PICO 头显的增强现实校园导览系统。它将地标识别、多媒体展示和大语言模型驱动的虚拟向导「叮东」结合起来，支持游客从听取讲解逐步转向自主提问。

<p align="center">
  <a href="docs/screenshots/guide-side.jpg"><img src="docs/screenshots/guide-side.jpg" alt="佩戴头显并操作手柄" width="48%"></a>
  <a href="docs/screenshots/guide-front.jpg"><img src="docs/screenshots/guide-front.jpg" alt="校园中的头显佩戴正面视图" width="48%"></a>
  <br>
  <em>四牌楼校区现场演示 · 头显与双手柄</em>
</p>

## 系统架构

当前地标决定 Unity 客户端展示哪些内容，也为对话提供上下文。游客可以直接说出问题或选择问题卡。启用检索增强生成（RAG）后，向导会参考地标资料和本站的对话记录作答。

<p align="center">
  <a href="docs/screenshots/architecture.png"><img src="docs/screenshots/architecture.png" width="100%" alt="地标识别、导览交互、知识检索与语音服务"></a>
  <br>
  <em>图 1　蓝色标出头显端的导览流程，橙色标出问题从输入到语音回答的路径。</em>
</p>

## 实机演示

从四牌楼大门的路线图到前工院的建筑模型，游客可以按自己的节奏浏览。到了梅庵，游客可以选一个感兴趣的问题，听完回答后继续追问或前往下一站。

<table>
  <tr>
    <td align="center" width="50%"><a href="docs/screenshots/gate-route.jpg"><img src="docs/screenshots/gate-route.jpg" alt="大门路线导航" width="100%"></a><br><sub><b>(a)</b> 大门路线导航</sub></td>
    <td align="center" width="50%"><a href="docs/screenshots/engineering-model.jpg"><img src="docs/screenshots/engineering-model.jpg" alt="前工院三维模型" width="100%"></a><br><sub><b>(b)</b> 前工院三维模型</sub></td>
  </tr>
  <tr>
    <td align="center" width="50%"><a href="docs/screenshots/meian-question.jpg"><img src="docs/screenshots/meian-question.jpg" alt="梅庵问题卡" width="100%"></a><br><sub><b>(c)</b> 梅庵问题卡</sub></td>
    <td align="center" width="50%"><a href="docs/screenshots/meian-answer.jpg"><img src="docs/screenshots/meian-answer.jpg" alt="叮东的回答" width="100%"></a><br><sub><b>(d)</b> 叮东的回答</sub></td>
  </tr>
</table>
<p align="center"><em>图 2　PICO 头显实机画面。点击各图可查看原图。</em></p>

## 快速开始

**网页体验**　打开[四站互动地图](https://sbpshsjf.github.io/CampusAR__seu/#tour)对比地标今昔，或在[前工院模型](https://sbpshsjf.github.io/CampusAR__seu/#model)中切换原楼与现楼。

**头显体验**　下载[PICO APK](https://github.com/sbpshsjf/CampusAR__seu/releases/download/v48b-preview/CampusAR-v48b-PICO.apk)（[v48b 预览版](https://github.com/sbpshsjf/CampusAR__seu/releases/tag/v48b-preview)，399 MB）。首次使用 PICO 4 Ultra Enterprise 时，建议断网启动，输入 `901` 手动选站。体验图 2 的交互前，请先配置下方在线服务，再输入 `903` 并选择梅庵。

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
