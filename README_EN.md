![CampusAR · 影映东南](banner.jpg)

<img src="logo.png" width="40" align="right" alt="Dingdong">

[简体中文](README.md) · **English** · [**Explore the campus map ↗**](https://sbpshsjf.github.io/CampusAR__seu/?lang=en) · [Changelog](CHANGELOG.md)

# CampusAR · Sipailou campus tour

Join Dingdong, a squirrel guide, at four stops on Southeast University’s Sipailou campus. Follow the map, explore a building in 3D and ask about the history behind it.

[**Download PICO APK**](https://github.com/sbpshsjf/CampusAR__seu/releases/download/v48b-preview/CampusAR-v48b-PICO.apk) · [v48b preview](https://github.com/sbpshsjf/CampusAR__seu/releases/tag/v48b-preview) · 399 MB

**First visit** — On PICO 4 Ultra Enterprise, start offline and enter `901`. Select the campus gate to hear the first story. [Configure your own services](#online-services) before going online.

<details>
<summary>Install on a PICO headset</summary>

If you have an older debug build, back up your data before uninstalling it. The preview cannot replace it directly.

Enable USB debugging, connect the headset to a computer with ADB installed and run this command from the download folder.

```sh
adb install CampusAR-v48b-PICO.apk
```

</details>

## Headset views

| Find the next stop at the gate | Rotate the building model |
| --- | --- |
| [![Route map at the gate](docs/screenshots/gate-route.jpg)](docs/screenshots/gate-route.jpg) | [![Building model at the former Engineering Building](docs/screenshots/engineering-model.jpg)](docs/screenshots/engineering-model.jpg) |
| **Choose a question at Mei’an** | **Read Dingdong’s answer** |
| [![Question cards at Mei’an](docs/screenshots/meian-question.jpg)](docs/screenshots/meian-question.jpg) | [![Dingdong’s reply at Mei’an](docs/screenshots/meian-answer.jpg)](docs/screenshots/meian-answer.jpg) |

## Tour modes

Enter a code on the start screen. Codes from `904` onward allow manual group selection. To try the question cards shown above, choose `903` and listen to the narration at Mei’an.

| Code | Experience | Connection |
| --- | --- | --- |
| `901` | Select a stop and play its narration | Offline |
| `902` | Ask a question in your own words | Online Q&A |
| `903` | Ask freely or pick a starter question and a suggested follow-up | Online Q&A |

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

## Development and research

[Tour scripts](Assets/Script/Tour) · [Study tools and logs (Chinese)](ResearchTools/README.md)

<details>
<summary>Architecture and repository guide</summary>

## Architecture

![Tour, recognition, retrieval and voice interaction](docs/screenshots/architecture.png)

Blue arrows follow the tour. The Unity client identifies a landmark automatically or uses the visitor’s selection, then plays a recording. Each stop can offer archival images, information cards and interactive exhibits.

Orange arrows follow a question. Voice input is transcribed while cards provide text directly. With retrieval enabled, a language model uses relevant landmark material to answer. The diagram shows cloud speech services. Local Chinese speech recognition and synthesis are also available through Sherpa-ONNX.

## Repository guide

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
<summary>Roadmap</summary>

## Roadmap

These are proposed directions without committed dates. See the [changelog](CHANGELOG.md) for published work.

- [ ] Remove internal defaults, review redistribution rights and test installation, narration and Q&A on a separate headset.
- [ ] Record all four stops, including the Auditorium, from map selection to follow-up questions.
- [ ] Document the analysis workflow with synthetic sessions free of participant data.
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
