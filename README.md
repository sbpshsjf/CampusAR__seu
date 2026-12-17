<div align="center">

# CampusAR

**Progressive Landmark Exploration with LLM-Driven AR Guides**

影映东南 · Southeast University, Sipailou Campus

[![Project Page](https://img.shields.io/badge/Project%20Page-16466E?style=for-the-badge)](https://sbpshsjf.github.io/CampusAR__seu/?lang=en) [![3D Demo](https://img.shields.io/badge/3D%20Demo-296193?style=for-the-badge)](https://sbpshsjf.github.io/CampusAR__seu/?lang=en#model) [![PICO APK](https://img.shields.io/badge/PICO%20APK-B34D16?style=for-the-badge)](https://github.com/sbpshsjf/CampusAR__seu/releases/download/v48b-preview/CampusAR-v48b-PICO.apk) [![Study Tools](https://img.shields.io/badge/Study%20Tools-16466E?style=for-the-badge)](ResearchTools/README.md)

[📖 Introduction](#introduction) · [⚙️ System Overview](#system-overview) · [🎮 System in Action](#system-in-action) · [🚀 Getting Started](#getting-started)

English · [简体中文](README_ZH.md)

</div>

## Introduction

Pre-recorded tours introduce the history of a place but leave little room for questions that arise on site. **CampusAR** is an augmented reality tour system for PICO headsets. It combines landmark recognition, multimedia exhibits and an LLM-driven virtual guide named Dingdong so visitors can move from listening to asking their own questions.

<p align="center">
  <a href="docs/screenshots/guide-side.jpg"><img src="docs/screenshots/guide-side.jpg" alt="Side view of the headset and controllers" width="48%"></a>
  <a href="docs/screenshots/guide-front.jpg"><img src="docs/screenshots/guide-front.jpg" alt="Front view of the headset on campus" width="48%"></a>
  <br>
  <em>On campus at Sipailou with a headset and two handheld controllers.</em>
</p>

## System Overview

The current landmark determines which media the Unity client displays and provides context for dialogue. Visitors can speak or select a question card. With retrieval-augmented generation (RAG) enabled, the guide draws on landmark records and recent dialogue at that stop to answer.

<p align="center">
  <a href="docs/screenshots/architecture.png"><img src="docs/screenshots/architecture.png" width="100%" alt="Landmark recognition, guide interaction, retrieval and speech services"></a>
  <br>
  <em>Figure 1. Blue traces the tour on the headset. Orange follows a question from input to spoken response.</em>
</p>

## System in Action

Visitors can check the route at the campus gate and inspect a 3D model at the Engineering Building. At Mei’an, they can choose a question, hear the guide’s response and decide whether to ask a follow-up or move on.

<table>
  <tr>
    <td align="center" width="50%"><a href="docs/screenshots/gate-route.jpg"><img src="docs/screenshots/gate-route.jpg" alt="Route at the campus gate" width="100%"></a><br><sub><b>(a)</b> Route at the campus gate</sub></td>
    <td align="center" width="50%"><a href="docs/screenshots/engineering-model.jpg"><img src="docs/screenshots/engineering-model.jpg" alt="Engineering Building in 3D" width="100%"></a><br><sub><b>(b)</b> Engineering Building in 3D</sub></td>
  </tr>
  <tr>
    <td align="center" width="50%"><a href="docs/screenshots/meian-question.jpg"><img src="docs/screenshots/meian-question.jpg" alt="Question cards at Mei’an" width="100%"></a><br><sub><b>(c)</b> Question cards at Mei’an</sub></td>
    <td align="center" width="50%"><a href="docs/screenshots/meian-answer.jpg"><img src="docs/screenshots/meian-answer.jpg" alt="Dingdong’s response" width="100%"></a><br><sub><b>(d)</b> Dingdong’s response</sub></td>
  </tr>
</table>
<p align="center"><em>Figure 2. In-headset views on PICO. Select any panel for the full image.</em></p>

## Getting Started

**Web demo**　Explore the [four-stop map](https://sbpshsjf.github.io/CampusAR__seu/?lang=en#tour) or compare two generations of the [Engineering Building in 3D](https://sbpshsjf.github.io/CampusAR__seu/?lang=en#model).

**Headset demo**　Download the [PICO APK](https://github.com/sbpshsjf/CampusAR__seu/releases/download/v48b-preview/CampusAR-v48b-PICO.apk) ([v48b preview](https://github.com/sbpshsjf/CampusAR__seu/releases/tag/v48b-preview), 399 MB) for PICO 4 Ultra Enterprise. Start offline with `901` and choose a stop. To try Figure 2, configure online services below, enter `903` and select Mei’an.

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
