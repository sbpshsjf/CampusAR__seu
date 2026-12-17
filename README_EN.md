![CampusAR · 影映东南](banner.jpg)

[![Release](https://img.shields.io/github/v/release/sbpshsjf/CampusAR__seu?include_prereleases&sort=date)](https://github.com/sbpshsjf/CampusAR__seu/releases) [![Downloads](https://img.shields.io/github/downloads/sbpshsjf/CampusAR__seu/total)](https://github.com/sbpshsjf/CampusAR__seu/releases) [![Stars](https://img.shields.io/github/stars/sbpshsjf/CampusAR__seu)](https://github.com/sbpshsjf/CampusAR__seu/stargazers) [![Last commit](https://img.shields.io/github/last-commit/sbpshsjf/CampusAR__seu)](https://github.com/sbpshsjf/CampusAR__seu/commits/main/)

<img src="logo.png" width="54" align="right" alt="Dingdong">

[简体中文](README.md) · **English** · [Changelog](CHANGELOG.md) · [Roadmap](#roadmap)

# CampusAR · Explore Southeast University’s Sipailou campus

Put on a PICO 4 Ultra Enterprise headset and follow Dingdong, a squirrel guide, from the campus gate to the Auditorium, Mei’an and the former Engineering Building. Check the route, listen to a story, rotate a building model or ask about the landmark in front of you.

[**Download the PICO APK · v48b preview (399 MB)**](https://github.com/sbpshsjf/CampusAR__seu/releases/download/v48b-preview/CampusAR-v48b-PICO.apk) · [Installation notes and SHA-256](https://github.com/sbpshsjf/CampusAR__seu/releases/tag/v48b-preview)

> Start offline with code `901`. The preview retains an internal HTTP endpoint and an assistant ID. [Configure your own services](#online-services) before going online. Back up your data before uninstalling an old debug build. Its signing certificate differs from the preview’s.

[Headset views](#headset-views) · [Tour modes](#tour-modes) · [Architecture](#architecture) · [Build the APK](#build-the-apk) · [Tour scripts](Assets/Script/Tour)

## Headset views

| Campus gate · Plan your route | Former Engineering Building · Inspect a model |
| --- | --- |
| ![Map and tour progress at the gate](docs/screenshots/gate-route.jpg) | ![Building model and controls](docs/screenshots/engineering-model.jpg) |
| See which stops you have visited and where to go next. | Turn the model to compare it with the building in front of you. |

### Ask Dingdong at Mei’an

What role did Mei’an play in the university’s history? After the narration, use the controller to select a question. Dingdong answers in the context of your current stop.

| Pick a question | Read the answer |
| --- | --- |
| ![Question cards at Mei’an](docs/screenshots/meian-question.jpg) | ![Dingdong’s answer](docs/screenshots/meian-answer.jpg) |

## Tour modes

Enter a demo code on the study start screen. Codes from `904` onward allow manual group selection.

| Code | Mode | What to try |
| --- | --- | --- |
| `901` | A · Narration | Select a landmark manually and play its recorded narration offline. |
| `902` | B · Free questions | Ask a question in your own words after the narration. |
| `903` | C · Guided questions | Ask freely or choose a starter card, then try a suggested follow-up. |

To reproduce the Mei’an example, configure online services, enter `903` and listen to the narration at Mei’an. The [research guide in Chinese](ResearchTools/README.md) explains session export, practice logs, time spent at each stop and question sources.

## Architecture

![Tour, recognition, retrieval and voice interaction](docs/screenshots/architecture.png)

Blue arrows follow the tour. The Unity client identifies a landmark automatically or uses the visitor’s selection, then plays a recording. Each stop can offer archival images, information cards and interactive exhibits.

Orange arrows follow a question. Voice input is transcribed while cards provide text directly. With retrieval enabled, a language model uses relevant landmark material to answer. The diagram shows cloud speech services. Local Chinese speech recognition and synthesis are also available through Sherpa-ONNX.

## Build the APK

1. Install **Unity 2022.3.15f1c1** through Unity Hub with Android Build Support, SDK & NDK Tools and OpenJDK. Install Git LFS and Python 3.

   ```sh
   git lfs install
   git clone https://github.com/sbpshsjf/CampusAR__seu.git
   cd CampusAR__seu
   git lfs pull
   ```

2. Extract the [PICO Unity Integration SDK 3.4.0](https://github.com/Pico-Developer/PICO-Unity-Integration-SDK/releases/tag/release_3.4.0). Point the script to the folder containing its `package.json`. Obtain the [Vuforia Engine 11.4.4 Unity UPM archive](https://developer.vuforia.com/downloads/sdk).

   ```sh
   python Setup/install-unity-sdks.py --pico "path/to/extracted-PICO-SDK" --vuforia "path/to/com.ptc.vuforia.engine-11.4.4.tgz"
   ```

3. Download and verify the local Chinese speech models.

   ```sh
   python Setup/restore-assets.py --download-models --models-only
   ```

4. Open the project root in Unity Hub. Under **Window → Package Manager → My Assets**, import [Cartoon FX Remaster Free](https://assetstore.unity.com/packages/vfx/particles/cartoon-fx-remaster-free-109565) and [Supercyan Character Pack Free Sample](https://assetstore.unity.com/packages/3d/characters/humanoids/character-pack-free-sample-79870) at their default paths. Run `python Setup/restore-assets.py` from the project root to verify assets and GUIDs.

5. Open `Assets/srtp.unity`, switch to Android under **File → Build Settings**, then choose **SRTP → Build Pico Android APK**. Enable USB debugging on the headset. Install your local build with the following command.

   ```sh
   adb install -r Builds/srtp_pico_xr_pxrloader_vst_alpha.apk
   ```

## Online services

Automatic recognition sends camera images to your vision service. Questions go to the selected backend. Manual selection and prerecorded narration work offline.

1. Copy the [DeepSeek](Setup/qa_config.deepseek.example.json) or [RAGFlow](Setup/qa_config.ragflow.example.json) example outside the repository as `qa_config.json`. Supply your own service settings. RAGFlow requires a separate deployment. Automatic recognition needs an endpoint and model that accept images.
2. Launch the app once, push the file to the headset, then restart the app. In Unity, use **SRTP → 问答 → 服务器地址…** to locate the editor configuration.

   ```sh
  adb push /path/to/qa_config.json /storage/emulated/0/Android/data/com.srtp.pico4/files/qa_config.json
  ```

3. For Vuforia image tracking, set your own App License Key locally. Keep keys and live service settings out of commits.

## Repository guide

| Path | Contents |
| --- | --- |
| [Assets/Script](Assets/Script) | Tour logic, camera, recognition, Q&A and interaction |
| [Assets/Tour](Assets/Tour) | Interface, characters and landmarks |
| [Native](Native) | PICO and Vuforia bridges |
| [Packages](Packages) and [ProjectSettings](ProjectSettings) | Dependencies and Unity settings |
| [Setup](Setup) | SDK installation, asset checks and sample configurations |
| [ResearchTools](ResearchTools) | Optional study utilities and offline analysis |

Third-party components retain their own terms. Obtain SDKs, restricted assets and speech models separately as described above. The Chinese Matcha voice uses the Baker dataset, identified upstream as non-commercial. See [Sherpa-ONNX speech models](https://github.com/k2-fsa/sherpa-onnx/releases/tag/tts-models).

## Roadmap

These are proposed directions without committed dates. See the [changelog](CHANGELOG.md) for published work.

- [ ] Remove internal defaults, review redistribution rights and test installation, narration and Q&A on a separate headset.
- [ ] Record all four stops, including the Auditorium, from map selection to follow-up questions.
- [ ] Document the analysis workflow with synthetic sessions free of participant data.
- [ ] Automate checks for documentation links, sample configurations and Unity references.
