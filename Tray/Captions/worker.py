"""Optional, offline CPU worker. No capture hooks, uploads, or background service."""
import json
import os
import pathlib
import sys


def progress(percent, message):
    print(json.dumps({"percent": int(percent), "message": message}), flush=True)


def setup(root):
    import tarfile
    root = pathlib.Path(root)
    with tarfile.open(root / "segmentation.tar.bz2") as archive:
        for member in archive.getmembers():
            if member.isfile() and (member.name.endswith("/model.onnx") or "LICENSE" in member.name.upper()):
                if member.size > 40_000_000:
                    raise ValueError("Unexpected segmentation model size")
                name = "segmentation.onnx" if member.name.endswith("/model.onnx") else "segmentation-LICENSE.txt"
                with archive.extractfile(member) as source, open(root / name, "wb") as target:
                    import shutil
                    shutil.copyfileobj(source, target)
    import av
    import faster_whisper
    import sherpa_onnx
    import PIL
    av.codec.Codec("libx264", "w")
    if not (root / "segmentation.onnx").is_file():
        raise ValueError("Speaker segmentation model missing")
    progress(100, "Local captions ready")


def transcribe(root, audio_path, output):
    import wave
    import numpy as np
    import sherpa_onnx
    from faster_whisper import WhisperModel

    root = pathlib.Path(root)
    with wave.open(audio_path, "rb") as source:
        if source.getframerate() != 16000 or source.getnchannels() != 1 or source.getsampwidth() != 2:
            raise ValueError("Expected 16 kHz mono PCM")
        audio = np.frombuffer(source.readframes(source.getnframes()), dtype=np.int16).astype(np.float32) / 32768
    if len(audio) > 16000 * 7200:
        raise ValueError("Generate captions for clips up to two hours long")
    progress(5, "Identifying speakers")
    config = sherpa_onnx.OfflineSpeakerDiarizationConfig(
        segmentation=sherpa_onnx.OfflineSpeakerSegmentationModelConfig(
            pyannote=sherpa_onnx.OfflineSpeakerSegmentationPyannoteModelConfig(model=str(root / "segmentation.onnx")),
            num_threads=2, provider="cpu"),
        embedding=sherpa_onnx.SpeakerEmbeddingExtractorConfig(model=str(root / "speaker.onnx"), num_threads=2, provider="cpu"),
        clustering=sherpa_onnx.FastClusteringConfig(num_clusters=-1, threshold=0.5),
        min_duration_on=0.3, min_duration_off=0.5)
    if not config.validate():
        raise ValueError("Speaker model validation failed")
    diarizer = sherpa_onnx.OfflineSpeakerDiarization(config)
    def diarization_progress(done, total):
        progress(5 + 40 * done / max(1, total), "Identifying speakers")
        return 0
    turns = diarizer.process(audio, callback=diarization_progress).sort_by_start_time()
    identities = {}
    for turn in turns:
        identities.setdefault(turn.speaker, len(identities) + 1)
    def speaker(start, end):
        best = None
        overlap = 0
        for turn in turns:
            if turn.start > end:
                break
            amount = min(end, turn.end) - max(start, turn.start)
            if amount > overlap:
                overlap, best = amount, turn.speaker
        return f"Speaker {identities[best]}" if best is not None else "Voice"

    del diarizer
    progress(46, "Transcribing speech")
    model = WhisperModel(str(root / "whisper"), device="cpu", compute_type="int8", cpu_threads=2, num_workers=1, local_files_only=True)
    segments, info = model.transcribe(audio, beam_size=3, word_timestamps=True, vad_filter=True, condition_on_previous_text=False)
    cues = []
    for segment in segments:
        words = segment.words or []
        group = None
        for word in words:
            text = word.word.strip()
            if not text or word.end <= word.start:
                continue
            who = speaker(word.start, word.end)
            if group and (who != group["speaker"] or word.end - group["start"] > 3.5 or len(group["text"]) + len(text) > 64):
                cues.append(group)
                group = None
            if group is None:
                group = dict(start=word.start, end=word.end, speaker=who, text=text)
            else:
                group["end"] = word.end
                group["text"] += " " + text
        if group:
            cues.append(group)
        progress(min(99, 46 + 53 * segment.end / max(1, info.duration)), "Transcribing speech")
    pathlib.Path(output).write_text(json.dumps(cues, ensure_ascii=False), encoding="utf-8")
    progress(100, f"Generated {len(cues)} captions")


def burn(source, destination, captions_path, offset, show_speakers, place=1.0):
    import av
    from fractions import Fraction
    from PIL import ImageDraw, ImageFont
    cues = json.loads(pathlib.Path(captions_path).read_text(encoding="utf-8"))
    with av.open(source) as reader, av.open(destination, "w") as writer:
        video = reader.streams.video[0]
        encoded = None
        audio = {}
        # Preserve source stream order: Bread Clip's per-source gain metadata
        # refers to those indices, including the compatibility mix.
        for stream in reader.streams:
            if stream.index == video.index:
                encoded = writer.add_stream("libx264", rate=max(1, min(240, round(float(video.average_rate or 30)))))
            elif stream.type == "audio":
                audio[stream.index] = writer.add_stream_from_template(stream)
            else:
                raise ValueError("Caption export supports one video with audio tracks")
        encoded.width, encoded.height = video.codec_context.width, video.codec_context.height
        encoded.pix_fmt = "yuv420p"
        encoded.options = {"preset": "veryfast", "crf": "18", "threads": "2"}
        encoded.time_base = video.time_base
        encoded.codec_context.time_base = video.time_base
        font_path = str(pathlib.Path(os.environ.get("WINDIR", "C:/Windows")) / "Fonts/segoeuib.ttf")
        font = ImageFont.truetype(font_path, max(16, round(encoded.height * .036)))
        margin = max(12, round(encoded.height * .04))
        duration = float(reader.duration or 1) / av.time_base
        at = 0
        last_percent = -1
        for packet in reader.demux():
            if packet.stream.type == "video":
                for frame in packet.decode():
                    time = float(frame.time or 0)
                    absolute = time + offset
                    while at < len(cues) and cues[at]["end"] <= absolute:
                        at += 1
                    image = frame.to_image()
                    if at < len(cues) and cues[at]["start"] <= absolute < cues[at]["end"]:
                        cue = cues[at]
                        text = (cue["speaker"] + ": " if show_speakers else "") + cue["text"]
                        drawing = ImageDraw.Draw(image, "RGBA")
                        lines, line = [], ""
                        for word in text.split():
                            candidate = (line + " " + word).strip()
                            if line and drawing.textlength(candidate, font=font) > encoded.width * .86:
                                lines.append(line)
                                line = word
                            else:
                                line = candidate
                        if line:
                            lines.append(line)
                        wrapped = "\n".join(lines)
                        bbox = drawing.multiline_textbbox((0, 0), wrapped, font=font, spacing=4)
                        w, h = bbox[2] - bbox[0], bbox[3] - bbox[1]
                        x = (encoded.width - w) / 2
                        # 1 is the bottom of the picture and 0 is the top.
                        y = margin + 12 + max(0, encoded.height - 2 * margin - h - 24) * place
                        drawing.rounded_rectangle((x - 12, y - 8, x + w + 12, y + h + 8), radius=8, fill=(5, 5, 7, 205))
                        drawing.multiline_text((x, y - bbox[1]), wrapped, font=font, fill="white", spacing=4, align="center")
                    rendered = av.VideoFrame.from_image(image)
                    rendered.pts, rendered.time_base = frame.pts, frame.time_base
                    for result in encoded.encode(rendered):
                        writer.mux(result)
                    percent = min(99, int(time / max(.1, duration) * 100))
                    if percent != last_percent:
                        progress(percent, "Rendering captions")
                        last_percent = percent
            elif packet.stream.index in audio and packet.dts is not None:
                packet.stream = audio[packet.stream.index]
                writer.mux(packet)
        for packet in encoded.encode():
            writer.mux(packet)
    progress(100, "Captioned copy ready")


if __name__ == "__main__":
    command, *args = sys.argv[1:]
    if command == "setup":
        setup(*args)
    elif command == "transcribe":
        transcribe(*args)
    elif command == "burn":
        burn(*args[:3], float(args[3]), args[4] == "1", min(1.0, max(0.0, float(args[5]))) if len(args) > 5 else 1.0)
    else:
        raise ValueError("Unknown caption operation")
