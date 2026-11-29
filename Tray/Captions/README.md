# Optional local AI captions

No AI runtime or model ships in the portable app. Edit clip → Captions offers an
explicit, cancellable download (~237 MB; allow 1 GB free during installation).
All asset sizes and SHA-256 hashes are pinned in downloads.json. Runtime files
are isolated under the user's InstantReplay/Addons/Captions-v1 directory.

The download includes an embedded Python runtime, faster-whisper (tiny,
multilingual, CPU int8), sherpa-onnx speaker segmentation/embedding, PyAV and
Pillow. Native code runs only in a child process at below-normal priority with
two CPU threads. No GPU AI dependency, system Python, account, API key, uploads,
telemetry or inference-time network access is required. Temporary decoded audio
and transcripts are deleted on completion/cancellation. No AI process runs idle.

The toggle generates captions and automatically detects anonymous speakers.
Speaker identities are local to each clip, not verified people or Discord names.
Review captions to correct text, rename speakers or delete mistaken captions.
Game voices, noise and overlapping speech may be misidentified. Clips up to two
hours are supported. AI is optional; capture/edit/share continue without it.

Captions render in preview and are burned into exported/shared video copies,
following the selected trim. Audio streams/names/gains remain intact. Turning
captions off preserves corrections in the current editing session. Reset all
edits clears them after confirmation. Original media is never modified.

Pinned upstream sources and licensing:

- Python: https://www.python.org/ (PSF; embedded runtime LICENSE.txt retained)
- faster-whisper: https://github.com/SYSTRAN/faster-whisper (MIT)
- Whisper model: https://huggingface.co/Systran/faster-whisper-tiny and
  https://github.com/openai/whisper (MIT)
- sherpa-onnx: https://github.com/k2-fsa/sherpa-onnx (Apache-2.0);
  converted pyannote segmentation and 3D-Speaker CAMPPlus embedding are downloaded
  from its speaker-segmentation-models/speaker-recongition-models releases.
- PyAV: https://pyav.org/ (BSD); its wheel includes FFmpeg components and notices.
- Pillow: https://python-pillow.org/ (MIT-CMU).

Wheel metadata/licenses remain in the installed add-on. Downloaded archives are
removed after successful setup. Update/redistribution must recheck upstream
model/dependency licenses and regenerate hashes if any asset changes.
