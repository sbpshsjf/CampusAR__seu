# CampusAR · License scope and third-party notices

The [MIT License](LICENSE) covers only original CampusAR source code, including project-authored application logic, native bridges, build scripts, analysis tools and website code. A file’s location does not determine ownership. Separately licensed code and third-party portions of mixed files retain their own terms.

**Excluded from the MIT grant** are photographs, screenshots, artwork, characters, UI assets, 3D models, animations, Unity scenes and prefabs, audio, video, fonts, model weights, landmark content, documentation, papers, figures, datasets, questionnaires, experiment logs and results. All rights in these materials remain with their respective holders, subject to any separate licenses. The MIT grant does not cover the APK as a whole.

## 授权范围

[MIT 许可证](LICENSE) 仅适用于 CampusAR 原创源代码，包括自主编写的应用逻辑、原生桥接代码、构建脚本、分析工具和网站代码。目录位置不决定权属。混合文件中的第三方代码和另有许可的部分遵循各自条款。

照片、截图、美术与角色素材、界面资源、三维模型、动画、Unity 场景及预制体、音视频、字体、模型权重、地标内容、文档、论文、插图、数据集、问卷、实验日志及结果均不在本项目 MIT 授权范围内。相关权利归各权利人所有，另有授权的按其条款执行。APK 整包不适用本项目的 MIT 授权。

## Third-party components · 第三方组件

This index points to bundled notices and upstream terms. Retain applicable notices when redistributing components. Check the exact versions used in your build, including dependencies downloaded separately.

| Component | License or reference |
| --- | --- |
| Unity, XR and Unity packages | [Package manifest](Packages/manifest.json) · [Unity terms](https://unity.com/legal). See each package for its license. |
| PICO Unity Integration SDK and Vuforia Engine | [PICO SDK](https://github.com/Pico-Developer/PICO-Unity-Integration-SDK) · [Vuforia SDK](https://developer.vuforia.com/downloads/sdk). Vendor terms apply separately. |
| Microsoft Mixed Reality Toolkit | [Core MIT notice](Assets/MRTK/Core/License.txt) · [Async utilities](Assets/MRTK/Core/Utilities/Async/License.md) · [Controller models](Assets/MRTK/SDK/StandardAssets/Controllers/Visuals/Models/LICENSE.md). See also the notices in each MRTK module. |
| QuickOutline and DOTween | [QuickOutline MIT notice](Assets/QuickOutline/License.txt) · [Demigiant notice](Assets/Plugins/Demigiant/DOTween/readme.txt) · [DOTween license](https://dotween.demigiant.com/license.php) |
| Gson and Material Icons | [Gson](https://github.com/google/gson) · [Material Design Icons](https://github.com/google/material-design-icons) · [Apache License 2.0](https://www.apache.org/licenses/LICENSE-2.0) |
| Speech and inference | [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx) · [ONNX Runtime](https://github.com/microsoft/onnxruntime). Check the Unity wrapper and native libraries separately. |
| Speech models | [Model releases](https://github.com/k2-fsa/sherpa-onnx/releases/tag/tts-models) · [Setup script](Setup/restore-assets.py). Model and dataset terms are separate from runtime licenses. The Chinese Matcha voice uses the Baker dataset, marked for non-commercial use upstream. Check the vocoder terms separately. |
| Fonts | SIL Open Font License notices for [Liberation Sans](Assets/TextMesh%20Pro/Fonts/LiberationSans%20-%20OFL.txt), [Source Han Sans](Assets/TextMesh%20Pro/Fonts/Source%20Han%20Sans%20-%20OFL.txt), [Source Han Serif](Assets/ThirdParty/SourceHanSerifSC/LICENSE.txt) and [Selawik](Assets/MRTK/StandardAssets/Fonts/LICENSE.txt). |
| Kenney | [UI Pack](Assets/ui/License.txt) and [Interface Sounds](Assets/ThirdParty/KenneyInterfaceSounds/License.txt) carry CC0 notices. |
| Unity Asset Store | [Cartoon FX Remaster Free](https://assetstore.unity.com/packages/vfx/particles/cartoon-fx-remaster-free-109565) · [Supercyan Character Pack Free Sample](https://assetstore.unity.com/packages/3d/characters/humanoids/character-pack-free-sample-79870). Obtain separately under the applicable asset terms. |

以上为主要组件的许可索引。分发时请保留适用的版权和许可声明，核对实际构建版本及另行下载的依赖。中文 Matcha 语音使用的 Baker 数据集由上游标注为限非商业使用。模型、声码器和数据集的授权需分别核对。
