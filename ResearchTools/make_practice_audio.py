"""练习点讲解音频（A/B/C 实验，2026-10-17）：用 App 同款离线语音（sherpa-onnx 1.13.0 + matcha-icefall-zh-baker + vocos-22khz-univ）
把研究配置里 practice.narrationText 合成成 WAV（22050 Hz、单声道、16 位）。

做法与 App 的回答朗读相同：一句一句合成（baker 声音不读「」；——…（）《》等符号，读不好长句），句间留 0.35 s 停顿；
「；」换成「，」，「」去掉。baker 每次合成的长短略有不同，属正常。
--asr-dir 给出 Paraformer 模型目录时，再用离线识别把合成的声音转回文字，打印出来人工核对读音。

先建虚拟环境：python -m venv venv_tts，再 venv_tts/Scripts/pip install sherpa-onnx==1.13.0 numpy
用法（项目根目录下）：
  venv_tts/Scripts/python -I ResearchTools/make_practice_audio.py \
    --text-from Assets/Resources/Research/research_config.json \
    --model-dir Assets/StreamingAssets/SherpaOnnx/tts-models/matcha-icefall-zh-baker \
    --vocoder Assets/StreamingAssets/SherpaOnnx/tts-models/matcha-icefall-zh-baker/vocos-22khz-univ.onnx \
    --out Assets/Tour/Research/practice_narration.wav \
    [--asr-dir Assets/StreamingAssets/SherpaOnnx/asr-models/sherpa-onnx-paraformer-zh-small-2024-03-09]
"""
import argparse
import json
import os
import re
import sys
import wave

import numpy as np
import sherpa_onnx

GAP_SECONDS = 0.35
LEAD_SECONDS = 0.2


def sentences(text):
    """按句末标点切句；去掉 baker 不读的引号，分号换成逗号。"""
    text = text.replace("「", "").replace("」", "").replace("；", "，").replace(";", "，")
    parts = re.split(r"(?<=[。！？!?])", text)
    return [p.strip() for p in parts if p.strip()]


def build_tts(model_dir, vocoder, threads):
    fsts = ",".join(os.path.join(model_dir, f) for f in ("phone.fst", "date.fst", "number.fst") if os.path.exists(os.path.join(model_dir, f)))
    config = sherpa_onnx.OfflineTtsConfig(
        model=sherpa_onnx.OfflineTtsModelConfig(
            matcha=sherpa_onnx.OfflineTtsMatchaModelConfig(
                acoustic_model=os.path.join(model_dir, "model-steps-3.onnx"), vocoder=vocoder,
                lexicon=os.path.join(model_dir, "lexicon.txt"), tokens=os.path.join(model_dir, "tokens.txt")),
            num_threads=threads, provider="cpu"),
        rule_fsts=fsts, max_num_sentences=1)
    if not config.validate():
        raise SystemExit("语音合成配置无效，检查 --model-dir 和 --vocoder")
    return sherpa_onnx.OfflineTts(config)


def save(path, samples, rate):
    pcm = (np.clip(samples, -1.0, 1.0) * 32767.0).astype("<i2")
    os.makedirs(os.path.dirname(os.path.abspath(path)), exist_ok=True)
    with wave.open(path, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(rate)
        w.writeframes(pcm.tobytes())


def transcribe(asr_dir, samples, rate):
    asr = sherpa_onnx.OfflineRecognizer.from_paraformer(
        paraformer=os.path.join(asr_dir, "model.int8.onnx"), tokens=os.path.join(asr_dir, "tokens.txt"), num_threads=2)
    stream = asr.create_stream()
    stream.accept_waveform(rate, samples)
    asr.decode_stream(stream)
    return stream.result.text


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    ap = argparse.ArgumentParser(description="合成练习点讲解音频")
    ap.add_argument("--text-from", required=True, help="research_config.json（读 practice.narrationText）")
    ap.add_argument("--model-dir", required=True)
    ap.add_argument("--vocoder", required=True)
    ap.add_argument("--out", required=True)
    ap.add_argument("--asr-dir", default="")
    ap.add_argument("--threads", type=int, default=2)
    args = ap.parse_args()

    config = json.load(open(args.text_from, encoding="utf-8"))
    text = ((config.get("practice") or {}).get("narrationText") or "").strip()
    if not text:
        raise SystemExit("配置里没有 practice.narrationText")
    tts = build_tts(args.model_dir, args.vocoder, args.threads)
    rate = 0
    pieces = []
    for i, sentence in enumerate(sentences(text)):
        audio = tts.generate(sentence, sid=0, speed=1.0)
        if rate and audio.sample_rate != rate:
            raise SystemExit("采样率不一致")
        rate = audio.sample_rate
        if not pieces:
            pieces.append(np.zeros(int(rate * LEAD_SECONDS), dtype=np.float32))
        else:
            pieces.append(np.zeros(int(rate * GAP_SECONDS), dtype=np.float32))
        pieces.append(np.asarray(audio.samples, dtype=np.float32))
        print("%d. %.2f s  %s" % (i + 1, len(audio.samples) / float(rate), sentence))
    samples = np.concatenate(pieces)
    samples = np.concatenate([samples, np.zeros(int(rate * LEAD_SECONDS), dtype=np.float32)])
    save(args.out, samples, rate)
    print("写出 %s：%.2f s，%d Hz，单声道 16 位" % (args.out, len(samples) / float(rate), rate))
    if args.asr_dir:
        print("离线识别回读：" + transcribe(args.asr_dir, samples, rate))


if __name__ == "__main__":
    main()
