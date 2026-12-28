[![Introduction video with subtitles: the button turns red, and the spoken sentence appears word by word](docs/introduction.gif)](https://cdn.jsdelivr.net/gh/outsideuni/DictationButton@3f2bf9fa86f6bf0c72fe28ecc6d0497e8782ecb9/docs/introduction.mp4)

# Dictation Button

A floating button that types what you say into any text field in near real time: most words appear within 0.6 seconds, while you are still speaking.

**[▶ Watch with sound](https://cdn.jsdelivr.net/gh/outsideuni/DictationButton@3f2bf9fa86f6bf0c72fe28ecc6d0497e8782ecb9/docs/introduction.mp4)** · **[⬇ Download the latest version](https://github.com/outsideuni/DictationButton/releases/latest)** · Windows 10 and 11, 64-bit · [Android 10 or later](#android)

## Features

- **Near real time:** most words appear within 0.6 seconds after you say them, often in about 0.3 seconds, and correct themselves as the sentence goes on.[^speed]
- **Private:** speech recognition runs on your computer. Your voice is neither sent nor saved.
- **Doesn't read along:** the app never reads what is in your text fields or on your screen. It only types.
- **Free:** no account, no key, no subscription.
- **25 European languages:** the model detects the language and adds punctuation and capital letters.
- **Stays on:** switch tabs and programs while you speak. The text goes into the text field you are in. Outside of text fields, nothing is written or saved, and a click into the next one continues the dictation.
- **Numbers as digits:** "twenty-five" becomes 25, in English and German.
- **Spoken punctuation:** say "question mark", "exclamation mark", "colon" or "open quote", or "Fragezeichen", "Ausrufezeichen", "Doppelpunkt" or "Anführungszeichen" in German. Brackets and dashes work too.

[^speed]: Measured with version 2.6.1 on an AMD Ryzen 7 5700G with other programs running: three runs of 30 seconds of English speech, half of the words within 0.24 to 0.38 seconds, 69 to 86% within 0.6 seconds. Spoken punctuation marks wait for the next word or a pause. Slower or busy computers take longer.

Speech recognition uses [Parakeet v3](https://huggingface.co/nvidia/parakeet-tdt-0.6b-v3) by NVIDIA. In the right-click menu, you can choose Windows voice typing or OpenAI (with your own key) instead. Both send your voice to the cloud service, and OpenAI pastes the text through the clipboard.

## Quick start

1. Download the ZIP from the [latest release](https://github.com/outsideuni/DictationButton/releases/latest) and extract the whole folder.
2. Run `DictationButton.exe` and click the button.
3. The first time, the app asks before it downloads the speech model (671 MB). After that, it needs no internet.
4. Click into a text field, click the button and speak. Click again when you are done.

> [!NOTE]
> The EXE is not code-signed yet, so Windows SmartScreen may warn you the first time you start it.

More details are in [Manual.txt](Manual.txt).

## Android

The same button floats above your Android apps, also with speech recognition on the device.

1. Download `DictationButton-….apk` from the [latest release](https://github.com/outsideuni/DictationButton/releases/latest) on your phone and open it. Android asks you to allow installing apps from your browser.
2. Follow the steps in the app: allow the button and the microphone, then download the speech model (671 MB, once).
3. Tap the button, speak and tap again.

On Android 13 or later, you can turn on the accessibility service of the app. Then it types straight into the text field, live. Without it, the text goes to the clipboard, ready to paste.

> [!NOTE]
> The Android version is new, and version 2.6.1 has not been tested on a phone yet. It needs a 64-bit ARM phone (almost all current ones) and works best with 6 GB of memory or more. How fast the words appear depends on your phone. If something doesn't work, please [open an issue](https://github.com/outsideuni/DictationButton/issues).

## Requirements on Windows

- Windows 10 or 11, 64-bit, with .NET Framework 4.8
- About 1 GB of free disk space and 4 GB of memory
- A microphone

## Privacy

| What | What happens to it |
| --- | --- |
| Your voice | Stays in memory and is gone after the dictation. With Parakeet, it never leaves your computer. |
| Your text fields and screen | On Windows, they are never read. The app only asks whether the cursor is in a text field, not what is in there. On Android, only if you turn on the accessibility service, the app looks at the few characters right before the cursor to correct its own words. It stores none of them and skips password fields. |
| Keys and clicks (Windows) | Only during a dictation, the app notices that you pressed something, so it doesn't delete your own text. It remembers whether the last key was a space, tab or Enter, and nothing else. |
| Internet | Only for the one-time model download from huggingface.co, unless you choose a cloud service. |

## Build it yourself

This repository contains the Windows version.

You don't need Visual Studio. The build uses the C# compiler that comes with .NET Framework 4.8.

```powershell
powershell -ExecutionPolicy Bypass -File .\Build.ps1
```

The result is in `dist\`.

<details>
<summary>Source files</summary>

| File | Purpose |
| --- | --- |
| `src/Program.cs` | Entry point, replaces a running instance |
| `src/DictationButton.cs`, `src/ButtonImage.cs` | Floating button and main flow |
| `src/Microphone.cs` | Recording in memory |
| `src/Recognizer.cs` | Speech recognition with Parakeet |
| `src/Transcript.cs` | Live dictation: recognizes the running audio several times per second and improves the text |
| `src/Ear.cs` | Lets the recognition rest while nobody speaks |
| `src/Numbers.cs`, `src/Punctuation.cs` | Digits and spoken punctuation in English and German |
| `src/Typist.cs` | Types into the active window and corrects its own words |
| `src/TextField.cs` | Finds out whether the cursor is in a text field |
| `src/InputWatcher.cs` | Notices keys and clicks during a dictation |
| `src/SpeechModel.cs` | Model download with resume and checksum |
| `src/ClipboardPaste.cs`, `src/OpenAi.cs` | Alternative in the cloud |
| `src/Settings.cs`, `src/Native.cs` | Settings and Windows API calls |

</details>

## Third-party software

- [Parakeet TDT 0.6B v3](https://huggingface.co/nvidia/parakeet-tdt-0.6b-v3) by NVIDIA, licensed under [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). The app downloads the [int8 version converted for sherpa-onnx](https://huggingface.co/csukuangfj/sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8). The model is not part of this repository.
- [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx) 2.0.4, Apache-2.0, see [lib/sherpa-onnx-LICENSE.txt](lib/sherpa-onnx-LICENSE.txt)
- [ONNX Runtime](https://github.com/microsoft/onnxruntime), MIT, see [lib/onnxruntime-LICENSE.txt](lib/onnxruntime-LICENSE.txt)
