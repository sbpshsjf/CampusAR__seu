<div align="center">

# CampusAR

**Supporting Situated Questions and Follow-ups in AR Campus Tours**

Southeast University · Sipailou Campus · SRTP

[![Project Page](https://img.shields.io/badge/Project%20Page-155346?style=for-the-badge)](https://sbpshsjf.github.io/CampusAR__seu/?lang=en) [![3D Demo](https://img.shields.io/badge/3D%20Demo-296193?style=for-the-badge)](https://sbpshsjf.github.io/CampusAR__seu/?lang=en#model) [![Study Tools](https://img.shields.io/badge/Study%20Tools-554D89?style=for-the-badge)](ResearchTools/README.md) [![PICO APK](https://img.shields.io/badge/PICO%20APK-974B31?style=for-the-badge)](https://github.com/sbpshsjf/CampusAR__seu/releases/download/v48b-preview/CampusAR-v48b-PICO.apk)

[Overview](#overview) · [Study Design](#study-design) · [Reproduce the Analysis](#reproduce-the-analysis) · [Getting Started](#getting-started) · [Citation](#citation)

[简体中文](README.md) · English

</div>

## Overview

**How do visitors decide what to ask after a landmark narration?** CampusAR is a PICO headset system for studying exploration at four stops on Southeast University’s Sipailou campus, including the gate, the former Engineering Building, the Auditorium and Mei’an. It lets researchers compare open-ended questions with a combination of starter cards and AI-generated follow-ups.

At Mei’an, visitors can ask Dingdong, the squirrel guide, a question in their own words or select a prompt about the building. The guide answers in context and may suggest a follow-up based on the exchange.

<p align="center">
  <a href="docs/screenshots/meian-question.jpg"><img src="docs/screenshots/meian-question.jpg" alt="Starter questions at Mei’an" width="48%"></a>
  <a href="docs/screenshots/meian-answer.jpg"><img src="docs/screenshots/meian-answer.jpg" alt="A landmark-specific answer" width="48%"></a>
  <br>
  <em>Figure 1. PICO views at Mei’an. A visitor selects a starter question (left) and receives an answer (right).</em>
</p>

## Study Design

All three conditions include landmark narration. They differ in whether visitors can ask questions and whether the guide offers prompts.

| Condition | Narration | Free questions | Starter cards | AI follow-ups | Demo code |
| :--- | :---: | :---: | :---: | :---: | :---: |
| A · Narration | ✓ | — | — | — | `901` |
| B · Open Q&A | ✓ | ✓ | — | — | `902` |
| C · Prompted Q&A | ✓ | ✓ | ✓ | ✓ | `903` |

**Interpreting the comparisons.** A versus B compares visits with and without open Q&A. B versus C examines the addition of both types of prompts. Because C introduces them together, this comparison cannot isolate the effect of AI-generated follow-ups.

The [analysis tools](ResearchTools/README.md) track active time at each stop, distinguish questions by source and count prompts shown and accepted. A visitor who never saw a prompt should be distinguished from one who chose to skip it.

## System Architecture

Unity identifies the current landmark from recognition or manual selection. Spoken questions are transcribed, while cards supply text directly. With retrieval enabled, the language model uses relevant passages from the landmark collection to answer.

<p align="center">
  <a href="docs/screenshots/architecture.png"><img src="docs/screenshots/architecture.png" alt="Tour, retrieval and Q&A pipeline" width="97%"></a>
  <br>
  <em>Figure 2. Tour flow (blue) and question answering (orange). The project also supports local speech processing with Sherpa-ONNX.</em>
</p>

[Tour client](Assets/Script/Tour) · [Follow-up client](Assets/Script/Tour/Research/FollowupClient.cs) · [Analysis script](ResearchTools/funnel_stats.py)

## Reproduce the Analysis

From the repository root, run the following commands with Python 3. The workflow uses **synthetic logs** and requires no headset, Unity installation or online service.

```sh
cd ResearchTools
python3 -I make_demo_log.py demo-logs
python3 -I funnel_stats.py demo-logs --include-simulated --check
python3 -I test_funnel.py
```

Expect 8 simulated sessions and 14 landmark visits, with one practice session excluded. See `demo-logs/_funnel/summary.md` for the report. These counts describe the test fixture and do not represent a participant sample.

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

## Online services

The preview includes an internal service address. Automatic recognition sends camera images to your vision service. Questions go to the selected backend.

<details>
<summary>Configure online services</summary>

1. Copy the [DeepSeek](Setup/qa_config.deepseek.example.json) or [RAGFlow](Setup/qa_config.ragflow.example.json) example outside the repository as `qa_config.json`. Supply your own service settings. RAGFlow requires a separate deployment. Automatic recognition needs an endpoint and model that accept images.
2. Launch the app once, push the file to the headset, then restart the app. In Unity, use **SRTP → 问答 → 服务器地址…** to locate the editor configuration.

   ```sh
   adb push /path/to/qa_config.json /storage/emulated/0/Android/data/com.srtp.pico4/files/qa_config.json
   ```

3. For Vuforia image tracking, set your own App License Key locally. Keep keys and live service settings out of commits.

</details>

<details>
<summary>Build from source</summary>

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
<summary>Roadmap</summary>

## Roadmap

See the [changelog](CHANGELOG.md) for published work.

- [ ] Remove internal defaults, review redistribution rights and test installation, narration and Q&A on a separate headset.
- [ ] Record all four stops, including the Auditorium, from map selection to follow-up questions.
- [x] Document the analysis workflow with synthetic sessions free of participant data.
- [ ] Automate checks for documentation links, sample configurations and Unity references.

</details>

<details>
<summary>Third-party licenses</summary>

Third-party components retain their own terms. Obtain SDKs, restricted assets and speech models separately as described above. The Chinese Matcha voice uses the Baker dataset, identified upstream as non-commercial. See [Sherpa-ONNX speech models](https://github.com/k2-fsa/sherpa-onnx/releases/tag/tts-models).

</details>

<details>
<summary>Repository activity</summary>

[![Release](https://img.shields.io/github/v/release/sbpshsjf/CampusAR__seu?include_prereleases&sort=date)](https://github.com/sbpshsjf/CampusAR__seu/releases) [![Downloads](https://img.shields.io/github/downloads/sbpshsjf/CampusAR__seu/total)](https://github.com/sbpshsjf/CampusAR__seu/releases) [![Stars](https://img.shields.io/github/stars/sbpshsjf/CampusAR__seu)](https://github.com/sbpshsjf/CampusAR__seu/stargazers) [![Last commit](https://img.shields.io/github/last-commit/sbpshsjf/CampusAR__seu)](https://github.com/sbpshsjf/CampusAR__seu/commits/main/)

</details>

## Citation

If you use CampusAR, please cite the [software release](CITATION.cff).

```bibtex
@software{campusar2026,
  author  = {{CampusAR Team}},
  title   = {{CampusAR}: An {AR} tour of Southeast University's Sipailou campus},
  year    = {2026},
  version = {v48b-preview},
  url     = {https://github.com/sbpshsjf/CampusAR__seu/releases/tag/v48b-preview}
}
```

[Changelog](CHANGELOG.md) · [Issues and feedback](https://github.com/sbpshsjf/CampusAR__seu/issues)
