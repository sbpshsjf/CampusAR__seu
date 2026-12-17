<div align="center">

# CampusAR · 影映东南

**增强现实校园导览中的情境提问与追问支持**

东南大学 · 四牌楼校区 · SRTP 项目组

[![Project Page](https://img.shields.io/badge/Project%20Page-155346?style=for-the-badge)](https://sbpshsjf.github.io/CampusAR__seu/) [![3D Demo](https://img.shields.io/badge/3D%20Demo-296193?style=for-the-badge)](https://sbpshsjf.github.io/CampusAR__seu/#model) [![Study Tools](https://img.shields.io/badge/Study%20Tools-554D89?style=for-the-badge)](ResearchTools/README.md) [![PICO APK](https://img.shields.io/badge/PICO%20APK-974B31?style=for-the-badge)](https://github.com/sbpshsjf/CampusAR__seu/releases/download/v48b-preview/CampusAR-v48b-PICO.apk)

[研究概览](#研究概览) · [实验设计](#实验设计) · [分析复现](#分析复现) · [快速开始](#快速开始) · [引用](#引用)

简体中文 · [English](README_EN.md)

</div>

## 研究概览

**听完地标讲解后，问题提示会如何影响游客的提问与探索？** CampusAR 是一套面向 PICO 头显的增强现实导览系统。游客在四牌楼大门、前工院、大礼堂和梅庵听取讲解，研究者可以比较不同提问方式下的地标停留时间和后续互动。

以梅庵为例，游客可以直接向松鼠向导「叮东」提问，也可以选取与梅庵相关的问题。系统结合当前地标作答，再根据对话内容决定是否提供追问。

<p align="center">
  <a href="docs/screenshots/meian-question.jpg"><img src="docs/screenshots/meian-question.jpg" alt="梅庵的起始问题卡" width="48%"></a>
  <a href="docs/screenshots/meian-answer.jpg"><img src="docs/screenshots/meian-answer.jpg" alt="叮东回答地标问题" width="48%"></a>
  <br>
  <em>图 1　梅庵实机画面。左图为起始问题卡，右图为选中问题后的回答。</em>
</p>

## 实验设计

三组均提供相同形式的地标讲解，区别在于讲解后能否提问，以及系统是否主动提供提示。

| 条件 | 地标讲解 | 自由提问 | 起始问题卡 | AI 追问 | 演示编号 |
| :--- | :---: | :---: | :---: | :---: | :---: |
| A · 讲解 | ✓ | — | — | — | `901` |
| B · 自由问答 | ✓ | ✓ | — | — | `902` |
| C · 提问支持 | ✓ | ✓ | ✓ | ✓ | `903` |

**如何解读组间差异？** 比较 A、B 两组，可以考察提供自由问答时游客的参观行为有何不同。比较 B、C 两组，可以考察增加问题提示后的行为差异。两类提示在 C 组同时引入，因此仅凭 B、C 两组的差异无法单独估计 AI 追问的作用。

[分析工具](ResearchTools/README.md)按站记录有效停留时间，区分自由提问、起始卡与追问，并分别统计提示的展示和接受次数。分析提示使用情况时，应区分「没有看到提示」和「看到后选择跳过」。

## 系统架构

Unity 根据识别结果或手动选择确定当前地标。语音问题先转为文字，问题卡直接提供文本。启用知识库检索时，系统从地标资料中检索相关内容，供语言模型生成回答。

<p align="center">
  <a href="docs/screenshots/architecture.png"><img src="docs/screenshots/architecture.png" alt="导览、检索与问答流程" width="97%"></a>
  <br>
  <em>图 2　蓝色表示导览流程，橙色表示问答流程。除图中的云端语音方案外，工程也支持本地 Sherpa-ONNX。</em>
</p>

[导览客户端](Assets/Script/Tour) · [追问模块](Assets/Script/Tour/Research/FollowupClient.cs) · [分析脚本](ResearchTools/funnel_stats.py)

## 分析复现

只需 Python 3，无需头显、Unity 或在线服务。在仓库根目录运行以下命令，用**模拟日志**验证分析流程。

```sh
cd ResearchTools
python3 -I make_demo_log.py demo-logs
python3 -I funnel_stats.py demo-logs --include-simulated --check
python3 -I test_funnel.py
```

预期输出为 8 个模拟会话、14 次地标访问，另有 1 个练习会话被排除。打开 `demo-logs/_funnel/summary.md` 查看汇总。以上数量仅用于核对脚本运行结果，不代表真实参与者样本量。

## 快速开始

**网页体验**　打开[四站互动地图](https://sbpshsjf.github.io/CampusAR__seu/#tour)对比地标今昔，或在[前工院模型](https://sbpshsjf.github.io/CampusAR__seu/#model)中切换原楼与现楼。

**头显体验**　下载[PICO APK](https://github.com/sbpshsjf/CampusAR__seu/releases/download/v48b-preview/CampusAR-v48b-PICO.apk)（[v48b 预览版](https://github.com/sbpshsjf/CampusAR__seu/releases/tag/v48b-preview)，399 MB）。首次使用 PICO 4 Ultra Enterprise 时，建议断网启动，输入 `901` 手动选站。体验图 1 的交互前，请先[配置在线服务](#体验与问答配置)，再输入 `903` 并选择梅庵。

<details>
<summary>如何安装到 PICO 头显？</summary>

如果已安装旧调试版，请先备份数据再卸载。预览版无法直接覆盖旧调试版。

开启头显的 USB 调试，连接已安装 ADB 的电脑，在安装包所在目录运行以下命令。

```sh
adb install CampusAR-v48b-PICO.apk
```

</details>

<details>
<summary>更多实机画面 · 四牌楼大门与前工院</summary>

<p align="center">
  <a href="docs/screenshots/gate-route.jpg"><img src="docs/screenshots/gate-route.jpg" alt="校门路线图" width="48%"></a>
  <a href="docs/screenshots/engineering-model.jpg"><img src="docs/screenshots/engineering-model.jpg" alt="前工院建筑模型" width="48%"></a>
</p>

</details>

## 体验与问答配置

预览版保留了实验内网配置。自动识别会把相机画面发送给视觉服务，问答会把问题发送给所选后端。

<details>
<summary>配置在线问答与识别</summary>

- 演示编号见[实验设计](#实验设计)。从 `904` 开始可手动选组。
- 在工程目录之外把 [DeepSeek 示例](Setup/qa_config.deepseek.example.json) 或 [RAGFlow 示例](Setup/qa_config.ragflow.example.json) 保存为 `qa_config.json`，填写自有服务参数。开启自动图像识别时，请配置支持图像输入的兼容端点和模型。工程提供 Unity 端客户端，RAGFlow 由使用者自行部署。
- 在 PICO 上启动应用一次后，将本地配置推到应用数据目录。退出并重新打开应用，让它重新读取配置。Unity 编辑器中可以通过 **SRTP → 问答 → 服务器地址…** 查看配置文件位置。

  ```sh
  adb push /path/to/qa_config.json /storage/emulated/0/Android/data/com.srtp.pico4/files/qa_config.json
  ```

- 使用 Vuforia 图像追踪时，在本地 Unity 工程的 Vuforia 配置里填入你自己的 App License Key。提交前清除实际 License Key 和问答配置。

</details>

<details>
<summary>从 Unity 源码构建 APK</summary>

## 安装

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
<summary>开发路线图</summary>

## 开发路线图

已发布的内容见[更新日志](CHANGELOG.md)。

- [ ] **公开体验包**　清空实验服务默认值，核对素材分发权限，在独立头显上验证安装、离线讲解和在线问答。
- [ ] **四站演示**　录制从地图选站到向叮东追问的完整实机流程，补上大礼堂的体验画面。
- [x] **研究复现**　提供不含参与者信息的合成会话样例，演示从日志导出到分析的步骤。
- [ ] **自动检查**　在提交时检查文档链接、配置示例和 Unity 资源引用。

</details>

<details>
<summary>第三方许可</summary>

第三方组件适用各自的许可。仓库保留随组件提供的许可文件，SDK、受许可限制的 Asset Store 素材和语音模型按上面的步骤取得。Matcha 中文语音合成模型使用 Baker 数据集训练，上游标注该数据集限非商业使用。 [Sherpa-ONNX 语音合成模型](https://github.com/k2-fsa/sherpa-onnx/releases/tag/tts-models)

</details>

<details>
<summary>仓库动态</summary>

[![Release](https://img.shields.io/github/v/release/sbpshsjf/CampusAR__seu?include_prereleases&sort=date)](https://github.com/sbpshsjf/CampusAR__seu/releases) [![Downloads](https://img.shields.io/github/downloads/sbpshsjf/CampusAR__seu/total)](https://github.com/sbpshsjf/CampusAR__seu/releases) [![Stars](https://img.shields.io/github/stars/sbpshsjf/CampusAR__seu)](https://github.com/sbpshsjf/CampusAR__seu/stargazers) [![Last commit](https://img.shields.io/github/last-commit/sbpshsjf/CampusAR__seu)](https://github.com/sbpshsjf/CampusAR__seu/commits/main/)

</details>

## 引用

如使用本项目，请引用对应的[软件版本](CITATION.cff)。

```bibtex
@software{campusar2026,
  author  = {{CampusAR Team}},
  title   = {{CampusAR}: An {AR} tour of Southeast University's Sipailou campus},
  year    = {2026},
  version = {v48b-preview},
  url     = {https://github.com/sbpshsjf/CampusAR__seu/releases/tag/v48b-preview}
}
```

[更新日志](CHANGELOG.md) · [问题与反馈](https://github.com/sbpshsjf/CampusAR__seu/issues)
