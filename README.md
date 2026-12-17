![CampusAR · 影映东南](banner.jpg)

[![Release](https://img.shields.io/github/v/release/sbpshsjf/CampusAR__seu?include_prereleases&sort=date)](https://github.com/sbpshsjf/CampusAR__seu/releases) [![Downloads](https://img.shields.io/github/downloads/sbpshsjf/CampusAR__seu/total)](https://github.com/sbpshsjf/CampusAR__seu/releases) [![Stars](https://img.shields.io/github/stars/sbpshsjf/CampusAR__seu)](https://github.com/sbpshsjf/CampusAR__seu/stargazers) [![Last commit](https://img.shields.io/github/last-commit/sbpshsjf/CampusAR__seu)](https://github.com/sbpshsjf/CampusAR__seu/commits/main/)

<img src="logo.png" width="54" align="right" alt="叮东">

**简体中文** · [English](README_EN.md) · [更新日志](CHANGELOG.md) · [开发路线图](#开发路线图)

# 影映东南 · 东南大学四牌楼校园 AR 导览

戴上 PICO 4 Ultra Enterprise，跟着松鼠向导「叮东」走访四牌楼大门、大礼堂、梅庵和前工院。你可以在实景中查看路线、听地标讲解、转动建筑模型，也可以围绕眼前的建筑继续提问。

[**下载 PICO APK · v48b 预览版（399 MB）**](https://github.com/sbpshsjf/CampusAR__seu/releases/download/v48b-preview/CampusAR-v48b-PICO.apk) · [安装说明与 SHA-256](https://github.com/sbpshsjf/CampusAR__seu/releases/tag/v48b-preview)

> 首次体验建议断网并输入 `901`。预览包保留实验内网配置，联网前请先[配置自己的服务](#体验与问答配置)。新签名无法覆盖旧调试版，卸载前请备份实验数据。

[实机截图](#头显里的校园) · [三种导览模式](#三种导览模式) · [系统架构](#系统架构) · [构建与安装 APK](#安装) · [配置在线问答](#体验与问答配置) · [查看导览脚本](Assets/Script/Tour)

## 头显里的校园

| 四牌楼大门 · 查看路线 | 前工院 · 探索建筑 |
| :--- | :--- |
| [![大门前的校园地图和游览进度](docs/screenshots/gate-route.jpg)](docs/screenshots/gate-route.jpg) | [![前工院实景中的三维建筑模型和控制面板](docs/screenshots/engineering-model.jpg)](docs/screenshots/engineering-model.jpg) |
| 打开地图，查看已经走过的站点和下一站。 | 对照眼前的楼体，换个角度观察三维模型。 |

### 在梅庵，向叮东提问

听完讲解，还想知道梅庵和哪段校史有关？用手柄选中问题卡，叮东就会结合当前地点作答。点击下图可查看头显画面的原图。

| 选择感兴趣的问题 | 查看叮东的回答 |
| :--- | :--- |
| [![梅庵前的叮东和推荐问题卡](docs/screenshots/meian-question.jpg)](docs/screenshots/meian-question.jpg) | [![叮东在梅庵前展示回答](docs/screenshots/meian-answer.jpg)](docs/screenshots/meian-answer.jpg) |

**离线体验**可以手动选择地标并收听预录讲解。**在线体验**需要自行配置服务。自动识别会将相机画面发送到配置的视觉服务，问答功能会将问题发送到所选后端。

## 三种导览模式

在同一个地标，听完讲解后，游客会想问什么？项目提供三种模式，用来研究自由提问和问题提示如何影响游客的探索行为。安装后，在实验开始页输入对应的演示编号即可选组。

| 编号 | 模式 | 体验方式 |
| --- | --- | --- |
| `901` | A · 讲解 | 手动选择地标，收听预录讲解。首次离线体验推荐从这里开始。 |
| `902` | B · 自由提问 | 听完讲解后，用自己的话向叮东提问。 |
| `903` | C · 问题提示 | 保留自由提问，也可以从问题卡开始，再根据回答选择 AI 推荐的追问。 |

想体验上图中的梅庵问答？先[配置在线服务](#体验与问答配置)，再输入 `903`，选择梅庵并听完讲解。

[研究工具与日志说明](ResearchTools/README.md)介绍了如何导出会话、区分练习与正式记录，以及分析各站停留时间、提问来源和问题卡的使用情况。

## 系统架构

Unity 客户端根据识别结果或手动选择确定当前地标，播放对应的预录讲解。游客可以从地标菜单打开历史影像、资料卡和互动内容，也可以向叮东提问。

[![系统架构图，展示地标识别、导览交互、知识库检索和语音问答流程](docs/screenshots/architecture.png)](docs/screenshots/architecture.png)

图中蓝色箭头表示导览流程，橙色箭头表示问答流程。语音问题先转成文字，问题卡则直接提供文本。采用知识库检索时，系统从地标资料中查找相关内容，交给大语言模型生成回答，再通过语音合成播报。图中展示了云端语音方案，公开工程也支持本地 Sherpa-ONNX 语音模型。

## 安装

以下步骤从 Unity 工程构建 APK。准备好开发环境后，依次安装 SDK、恢复资源并在 PICO 头显上安装应用。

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

3. 下载离线中文语音识别与合成模型，脚本会校验版本和文件哈希。

   ```sh
   python Setup/restore-assets.py --download-models --models-only
   ```

4. 用 Unity Hub 打开工程根目录。在 Unity 的 **Window → Package Manager → My Assets** 中导入下面两个免费的 Asset Store 素材包，保留默认路径。在命令行回到工程根目录，运行 `python Setup/restore-assets.py` 校验素材及 Unity GUID。 [Cartoon FX Remaster Free](https://assetstore.unity.com/packages/vfx/particles/cartoon-fx-remaster-free-109565) · [Supercyan Character Pack Free Sample](https://assetstore.unity.com/packages/3d/characters/humanoids/character-pack-free-sample-79870)

5. 打开 `Assets/srtp.unity`。使用 **File → Build Settings** 切换到 Android，然后选择 **SRTP → Build Pico Android APK**。生成的 APK 位于 `Builds/`。在开启 USB 调试的 PICO 头显上可以用 ADB 安装。

   ```sh
   adb install -r Builds/srtp_pico_xr_pxrloader_vst_alpha.apk
   ```

## 体验与问答配置

- 演示编号见[三种导览模式](#三种导览模式)。从 `904` 开始可手动选组。部分模式的问答和自动识别需要在线服务。
- 在工程目录之外把 [DeepSeek 示例](Setup/qa_config.deepseek.example.json) 或 [RAGFlow 示例](Setup/qa_config.ragflow.example.json) 保存为 `qa_config.json`，填写自有服务参数。开启自动图像识别时，请配置支持图像输入的兼容端点和模型。工程提供 Unity 端客户端，RAGFlow 由使用者自行部署。
- 在 PICO 上启动应用一次后，将本地配置推到应用数据目录。退出并重新打开应用，让它重新读取配置。Unity 编辑器中可以通过 **SRTP → 问答 → 服务器地址…** 查看配置文件位置。

  ```sh
  adb push /path/to/qa_config.json /storage/emulated/0/Android/data/com.srtp.pico4/files/qa_config.json
  ```

- 使用 Vuforia 图像追踪时，在本地 Unity 工程的 Vuforia 配置里填入你自己的 App License Key。提交前清除实际 License Key 和问答配置。

## 目录

| 路径 | 内容 |
|---|---|
| `Assets/Script/` | 导览、相机、识别、问答与 Unity 交互脚本 |
| `Assets/Tour/` | 导览 UI、角色和地点资源 |
| `Native/` | PICO 与 Vuforia 原生桥接源码 |
| `Packages/`、`ProjectSettings/` | Unity 依赖和工程设置 |
| `Setup/` | SDK 安装、资源校验与问答配置示例 |
| `ResearchTools/` | 可选的研究数据生成与离线分析工具 |

第三方组件适用各自的许可。仓库保留随组件提供的许可文件，SDK、受许可限制的 Asset Store 素材和语音模型按上面的步骤取得。Matcha 中文语音合成模型使用 Baker 数据集训练，上游标注该数据集限非商业使用。 [Sherpa-ONNX 语音合成模型](https://github.com/k2-fsa/sherpa-onnx/releases/tag/tts-models)

## 开发路线图

以下是拟议方向，具体范围和时间待定。已发布的内容见[更新日志](CHANGELOG.md)。

- [ ] **公开体验包**　清空实验服务默认值，核对素材分发权限，在独立头显上验证安装、离线讲解和在线问答。
- [ ] **四站演示**　录制从地图选站到向叮东追问的完整实机流程，补上大礼堂的体验画面。
- [ ] **研究复现**　提供不含参与者信息的合成会话样例，演示从日志导出到分析的步骤。
- [ ] **自动检查**　在提交时检查文档链接、配置示例和 Unity 资源引用。
