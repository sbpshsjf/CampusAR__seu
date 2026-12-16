# 东南大学四牌楼校园 AR 导览

面向 PICO 头显的 Unity 校园导览工程。包含校园地点选择、图文和语音导览、AR 交互，以及可选的在线语音问答和识别。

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

- 发布工程附带演示分组。在实验开始页可输入 `901` 进入 A 组，`902` 进入 B 组，`903` 进入 C 组。手动选组从 `904` 开始。部分模式的问答和自动识别需要在线服务。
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
