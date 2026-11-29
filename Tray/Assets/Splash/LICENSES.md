# Splash sound and tool provenance

All five recording sources are by Joseph SARDIN / BigSoundBank, released as CC0 (public-domain equivalent), permitting editing, redistribution and commercial use.

- Toaster, source 0442. https://bigsoundbank.com/toaster-s0442.html
- Brush, source 1961. https://bigsoundbank.com/brush-s1961.html
- Electric transformer, source 0064. https://bigsoundbank.com/electric-transformer-1-s0064.html
- Steam-train recording, source 0227. https://bigsoundbank.com/hiss-of-steam-train-1-s0227.html
- Recorded mbira note, source 2286. https://bigsoundbank.com/mbira-note-2-s2286.html
- License statement. https://bigsoundbank.com/licences.html

The included WAVs are short edited derivatives. The steam cue retains only a very quiet high-frequency air texture. Launch uses a filtered reversed brush fragment. Reveal uses a trimmed recorded tine, rather than a synthesized beep. Processing parameters are in audio-edit.json and tools/SplashArt/build_audio.py. PCM WAV, 48 kHz, stereo, 16-bit, with short de-click fades. No third-party service or audio model runs in the application.

The mascot is derived from the project's unchanged user-supplied Codex pet sheet. The toaster and lever derive from the existing user-approved Breadington artwork. These existing brand assets retain their project provenance. Authored recipes and exported atlases are in this folder.

Pixelbolt 0.11.0 is an MIT-licensed build-time CLI. https://github.com/skulitom/Pixelbolt
Only its generated PNG atlas is embedded in Bread Clip. Pixelbolt's JavaScript is not shipped or executed by the application. LibreSprite was evaluated as a GPL editor alternative. The deterministic JSON/PNG workflow fits the existing native renderer directly, so editor installation is unnecessary. Audacity can open every included WAV. The reproducible SciPy/Python build-time workflow performs the equivalent trim, EQ, gain and fade operations.
