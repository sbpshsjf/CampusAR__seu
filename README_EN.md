<div align="center">

# CampusAR

**Progressive Landmark Exploration with LLM-Driven AR Guides**

Southeast University · Sipailou Campus · SRTP

[![Project Page](https://img.shields.io/badge/Project%20Page-155346?style=for-the-badge)](https://sbpshsjf.github.io/CampusAR__seu/?lang=en) [![3D Demo](https://img.shields.io/badge/3D%20Demo-296193?style=for-the-badge)](https://sbpshsjf.github.io/CampusAR__seu/?lang=en#model) [![Study Tools](https://img.shields.io/badge/Study%20Tools-554D89?style=for-the-badge)](ResearchTools/README.md) [![PICO APK](https://img.shields.io/badge/PICO%20APK-974B31?style=for-the-badge)](https://github.com/sbpshsjf/CampusAR__seu/releases/download/v48b-preview/CampusAR-v48b-PICO.apk)

[Introduction](#introduction) · [System Overview](#system-overview) · [Progressive Exploration](#progressive-exploration) · [Getting Started](#getting-started) · [Research Tools](#research-tools)

[简体中文](README.md) · English

</div>

## Introduction

What might visitors want to know after hearing the story of Mei’an? CampusAR lets them explore four landmarks on Southeast University’s Sipailou campus with a PICO headset. At each stop, visitors can browse images, listen to narration and ask Dingdong, a virtual squirrel guide, about what they see.

## System Overview

The Unity client uses the current landmark to select tour media and give the language model context for each question. Visitors can select a landmark manually or use automatic recognition. With retrieval-augmented generation (RAG) enabled, the model also draws on relevant passages from the landmark collection.

```mermaid
flowchart LR
  L[Current landmark] --> M[Tour media]
  L --> Q["Landmark Q&A"]
  U[Voice or cards] --> Q
  K[Optional retrieval] -.-> Q
  Q --> G[Guide response]
```

[Full architecture diagram](docs/screenshots/architecture.png) · [Unity client](Assets/Script/Tour) · [Follow-up module](Assets/Script/Tour/Research/FollowupClient.cs)

## Progressive Exploration

At Mei’an, visitors can ask a question in their own words or choose a suggested question. After hearing Dingdong’s answer, they can follow a prompt, change the subject or move on to the next stop.

<p align="center">
  <a href="docs/screenshots/meian-question.jpg"><img src="docs/screenshots/meian-question.jpg" alt="Starter questions at Mei’an" width="48%"></a>
  <a href="docs/screenshots/meian-answer.jpg"><img src="docs/screenshots/meian-answer.jpg" alt="A landmark-specific answer" width="48%"></a>
  <br>
  <em>Figure 1. PICO views at Mei’an. A visitor selects a starter question (left) and receives an answer (right).</em>
</p>

## Getting Started

**Web demo**　Explore the [four-stop map](https://sbpshsjf.github.io/CampusAR__seu/?lang=en#tour) or compare two generations of the [Engineering Building in 3D](https://sbpshsjf.github.io/CampusAR__seu/?lang=en#model).

**Headset demo**　Download the [PICO APK](https://github.com/sbpshsjf/CampusAR__seu/releases/download/v48b-preview/CampusAR-v48b-PICO.apk) ([v48b preview](https://github.com/sbpshsjf/CampusAR__seu/releases/tag/v48b-preview), 399 MB) for PICO 4 Ultra Enterprise. Start offline with `901` and choose a stop. To try Figure 1, [configure online services](#online-services), enter `903` and select Mei’an.

<details>
<summary>Install on a PICO headset</summary>

If you have an older debug build, back up your data before uninstalling it. The preview cannot replace it directly.

Enable USB debugging, connect the headset to a computer with ADB installed and run this command from the download folder.

```sh
adb install CampusAR-v48b-PICO.apk
```

</details>

<details>
<summary>More headset views · Campus gate and Engineering Building</summary>

<p align="center">
  <a href="docs/screenshots/gate-route.jpg"><img src="docs/screenshots/gate-route.jpg" alt="Route map at the gate" width="48%"></a>
  <a href="docs/screenshots/engineering-model.jpg"><img src="docs/screenshots/engineering-model.jpg" alt="Engineering Building model" width="48%"></a>
</p>

</details>

### Online services

The preview includes an internal service address. Automatic recognition sends camera images to your vision service. Questions go to the selected backend.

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
