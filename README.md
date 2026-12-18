<div align="center">

# CampusAR

**Progressive Landmark Exploration with LLM-Driven AR Guides**

影映东南 · Southeast University, Sipailou Campus

[![Project Page](https://img.shields.io/badge/Project%20Page-16466E?style=for-the-badge)](https://sbpshsjf.github.io/CampusAR__seu/?lang=en) [![3D Demo](https://img.shields.io/badge/3D%20Demo-296193?style=for-the-badge)](https://sbpshsjf.github.io/CampusAR__seu/?lang=en#model) [![PICO APK](https://img.shields.io/badge/PICO%20APK-B34D16?style=for-the-badge)](https://github.com/sbpshsjf/CampusAR__seu/releases/download/v48b-preview/CampusAR-v48b-PICO.apk) [![Study Tools](https://img.shields.io/badge/Study%20Tools-16466E?style=for-the-badge)](ResearchTools/README.md)

[📖 Introduction](#introduction) · [⚙️ System Overview](#system-overview) · [🎮 Progressive Exploration](#progressive-exploration) · [🚀 Getting Started](#getting-started)

English · [简体中文](README_ZH.md)

</div>

## Introduction

**CampusAR lets visitors ask questions about the landmark in front of them.** On Southeast University’s Sipailou campus, visitors use a PICO headset to explore 3D models and follow up on narrated tours with Dingdong, an LLM-driven virtual guide.

<p align="center">
  <a href="docs/screenshots/campusar-teaser.jpg"><img src="docs/screenshots/campusar-teaser.jpg" width="100%" alt="Visitor wearing a PICO headset alongside two example headset views"></a><br>
  <strong>Figure 1.</strong> <em>On-site use alongside two headset views, a 3D model at the Engineering Building and a conversation at Mei’an.</em>
</p>

## System Overview

Unity loads media for the recognized or manually selected landmark. When visitors speak or select a question card, the guide uses the current landmark and recent dialogue as context. With retrieval-augmented generation (RAG) enabled, it also draws on relevant landmark records.

<p align="center">
  <a href="docs/screenshots/architecture.png"><img src="docs/screenshots/architecture.png" width="100%" alt="Unity tour client, landmark retrieval and speech services"></a><br>
  <strong>Figure 2.</strong> <em>The tour flow appears in blue and the path from question to spoken answer in orange.</em>
</p>

[Full-resolution diagram](docs/screenshots/architecture.png)

## Progressive Exploration

Visitors can check the route at the gate, inspect a building model or start a conversation at Mei’an. After each answer, they can ask a follow-up or continue to the next stop.

<p align="center">
  <a href="docs/screenshots/campusar-interactions.jpg"><img src="docs/screenshots/campusar-interactions.jpg" width="100%" alt="Route map, 3D model and two independent dialogue examples with enlarged text below"></a><br>
  <strong>Figure 3.</strong> <em>Two separate examples at Mei’an. Panel (c) asks about the Mei’an school of guqin music. Panel (d) answers a different question about the building’s history.</em>
</p>

<details>
<summary>Original screenshots and headset photos</summary>

[Route](docs/screenshots/gate-route.jpg) · [Model](docs/screenshots/engineering-model.jpg) · [Question](docs/screenshots/meian-question.jpg) · [Answer](docs/screenshots/meian-answer.jpg) · [Side view](docs/screenshots/guide-side.jpg) · [Front view](docs/screenshots/guide-front.jpg)

</details>

## Getting Started

**Web demo**　Explore the [four-stop map](https://sbpshsjf.github.io/CampusAR__seu/?lang=en#tour) or compare two generations of the [Engineering Building in 3D](https://sbpshsjf.github.io/CampusAR__seu/?lang=en#model).

**Headset demo**　Download the [PICO APK](https://github.com/sbpshsjf/CampusAR__seu/releases/download/v48b-preview/CampusAR-v48b-PICO.apk) ([v48b preview](https://github.com/sbpshsjf/CampusAR__seu/releases/tag/v48b-preview), 399 MB) for PICO 4 Ultra Enterprise. Start offline with `901` and choose a stop. To try the Q&A in Figure 3, configure online services below, enter `903` and select Mei’an.

The preview includes an internal service address. Automatic recognition sends camera images to your vision service. Questions go to the selected backend.

<details>
<summary>Install on a PICO headset</summary>

If you have an older debug build, back up your data before uninstalling it. The preview cannot replace it directly.

Enable USB debugging, connect the headset to a computer with ADB installed and run this command from the download folder.

```sh
adb install CampusAR-v48b-PICO.apk
```

</details>

<details>
<summary>Configure online services</summary>

Use `901` for narration, `902` for open Q&A or `903` for Q&A with prompts.

1. Copy the [DeepSeek](Setup/qa_config.deepseek.example.json) or [RAGFlow](Setup/qa_config.ragflow.example.json) example outside the repository as `qa_config.json`. Supply your own service settings. RAGFlow requires a separate deployment. Automatic recognition needs an endpoint and model that accept images.
2. Launch the app once, push the file to the headset, then restart the app. In Unity, use **SRTP → 问答 → 服务器地址…** to locate the editor configuration.

   ```sh
   adb push /path/to/qa_config.json /storage/emulated/0/Android/data/com.srtp.pico4/files/qa_config.json
   ```

3. For Vuforia image tracking, set your own App License Key locally. Keep keys and live service settings out of commits.

</details>

<details>
<summary>Build from source</summary>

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

</details>

<details>
<summary>Repository guide</summary>

| Path | Contents |
| --- | --- |
| [Assets/Script](Assets/Script) | Tour logic, camera, recognition, Q&A and interaction |
| [Assets/Tour](Assets/Tour) | Interface, characters and landmarks |
| [Native](Native) | PICO and Vuforia bridges |
| [Packages](Packages) and [ProjectSettings](ProjectSettings) | Dependencies and Unity settings |
| [Setup](Setup) | SDK installation, asset checks and sample configurations |
| [ResearchTools](ResearchTools) | Optional study utilities and offline analysis |

</details>

<details>
<summary>Third-party licenses</summary>

Third-party components retain their own terms. Obtain SDKs, restricted assets and speech models separately as described above. The Chinese Matcha voice uses the Baker dataset, identified upstream as non-commercial. See [Sherpa-ONNX speech models](https://github.com/k2-fsa/sherpa-onnx/releases/tag/tts-models).

</details>

## Research Tools

The [analysis tools](ResearchTools/README.md) summarize dwell time, question sources and follow-up prompt use at each landmark. Run the pipeline locally with synthetic logs.

<details>
<summary>Check the pipeline with Python 3</summary>

From the repository root, run the following commands with Python 3. The workflow uses **synthetic logs** and requires no headset, Unity installation or online service.

```sh
cd ResearchTools
python3 -I make_demo_log.py demo-logs
python3 -I funnel_stats.py demo-logs --include-simulated --check
python3 -I test_funnel.py
```

Expect 8 simulated sessions and 14 landmark visits, with one practice session excluded. See `demo-logs/_funnel/summary.md` for the report. These counts describe the test fixture and do not represent a participant sample.

</details>

[Cite the software](CITATION.cff) · [Changelog](CHANGELOG.md) · [Issues and feedback](https://github.com/sbpshsjf/CampusAR__seu/issues)
