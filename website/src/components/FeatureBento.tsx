import React, { useEffect, useState } from 'react';
import {
  Activity,
  Film,
  Gamepad2,
  History,
  Palette,
  Sliders,
  Volume2,
  VolumeX,
} from 'lucide-react';
import {
  FPS_OPTIONS,
  QUALITY_PROFILES,
} from '../data/breadClipData';
import './FeatureBento.css';

const REAL_CLIPS = [
  {
    id: 'clip-1',
    title: 'Edited Clip Export',
    meta: 'Real MP4 · 10.4 MB',
    src: '/media/videos/gameplay-1.mp4',
    poster: '/media/videos/gameplay-1.jpg',
  },
  {
    id: 'clip-2',
    title: 'Replay walkthrough',
    meta: 'Real MP4 · 16.0 MB',
    src: '/media/videos/gameplay-2.mp4',
    poster: '/media/videos/gameplay-2.jpg',
  },
];

export const FeatureBento: React.FC = () => {
  // Card 1: Instant Replay
  const [replaySec, setReplaySec] = useState(60);
  const [extracting, setExtracting] = useState(false);
  const [savedNotice, setSavedNotice] = useState(false);

  // Card 2: High-quality recording
  const [qualityIdx, setQualityIdx] = useState(2); // High 1440p
  const [fpsIdx, setFpsIdx] = useState(1); // 60

  // Card 3: Gaming Mode
  const [gamingMode, setGamingMode] = useState(true);

  // Card 4: Clip Library
  const [selectedClipIdx, setSelectedClipIdx] = useState(0);

  // Card 5: Capture Health (animated demo values)
  const [controlsOpen, setControlsOpen] = useState(false);
  const [healthTick, setHealthTick] = useState(0);

  // Card 6: Audio controls
  const [gameVol, setGameVol] = useState(100);
  const [micVol, setMicVol] = useState(85);
  const [discordVol, setDiscordVol] = useState(90);
  const [micMuted, setMicMuted] = useState(false);

  // Card 7: Customisation (real Dark / Light captures)
  const [themeVariant, setThemeVariant] = useState<'dark' | 'light'>('dark');

  useEffect(() => {
    if (!controlsOpen) return;
    const id = window.setInterval(() => {
      setHealthTick((t) => (t + 1) % 6);
    }, 1800);
    return () => window.clearInterval(id);
  }, [controlsOpen]);

  const triggerReplaySave = () => {
    setExtracting(true);
    setSavedNotice(false);
    window.setTimeout(() => {
      setExtracting(false);
      setSavedNotice(true);
    }, 650);
    window.setTimeout(() => setSavedNotice(false), 2600);
  };

  const activeQuality = QUALITY_PROFILES[qualityIdx];
  const activeFps = FPS_OPTIONS[fpsIdx];
  const activeClip = REAL_CLIPS[selectedClipIdx];
  const sampleQueue = [1, 2, 1, 2, 1, 1][healthTick];
  const sampleFrameMs = ['16.5', '16.6', '16.6', '16.7', '16.5', '16.6'][healthTick];

  return (
    <section id="library" className="section-block">
      <div className="container">
        <div className="bento-grid">

          <article className="bento-card">
            <div className="bento-head">
              <span className="bento-icon-badge badge-purple">
                <Film size={17} />
              </span>
              <div>
                <p className="section-label">Your clips</p>
                <h2 className="h2-section">All your best moments.<br /><span>One place.</span></h2>
                <p className="bento-desc">
                  Find and sort recordings by game, preview a clip, or trim and compress it for Discord. Your library lives on your PC.
                </p>
              </div>
            </div>

            <div className="bento-widget">
              <img className="showcase-image" src="/media/screens/product-clips.webp" alt="Bread Clip library with clip thumbnails and sorting filters" width={1444} height={931} loading="lazy" />
              <div className="real-clip-video-box">
                <video
                  key={activeClip.src}
                  src={activeClip.src}
                  controls
                  preload="none"
                  poster={activeClip.poster}
                  muted
                  playsInline
                  className="real-clip-video"
                />
              </div>

              <div className="mini-clip-list">
                {REAL_CLIPS.map((clip, i) => (
                  <button
                    key={clip.id}
                    type="button"
                    className={`mini-clip-row ${selectedClipIdx === i ? 'is-selected' : ''}`}
                    aria-pressed={selectedClipIdx === i}
                    onClick={() => setSelectedClipIdx(i)}
                  >
                    <span className="mini-clip-name">{clip.title}</span>
                    <span className="mini-clip-game">{clip.meta}</span>
                  </button>
                ))}
              </div>
            </div>
          </article>

          <article className="bento-card">
            <div className="bento-head">
              <span className="bento-icon-badge badge-bread">
                <Palette size={17} />
              </span>
              <div>
                <p className="section-label">Make it yours</p>
                <h2 className="h2-section">Your setup.<br /><span>Your Bread Clip.</span></h2>
                <p className="bento-desc">
                  Choose a theme and accent, rearrange Home widgets, or change the Edge Tab indicator. Tune recording quality, frame rate, replay length and shortcuts.
                </p>
              </div>
            </div>

            <div className="bento-widget custom-widget-layout">
              <div className="theme-swatch-list">
                <button
                  type="button"
                  className={`theme-chip-btn ${themeVariant === 'dark' ? 'is-selected' : ''}`}
                  aria-pressed={themeVariant === 'dark'}
                  onClick={() => setThemeVariant('dark')}
                >
                  <span className="theme-chip-dot" style={{ background: '#48d17a' }} />
                  <span>Dark</span>
                </button>
                <button
                  type="button"
                  className={`theme-chip-btn ${themeVariant === 'light' ? 'is-selected' : ''}`}
                  aria-pressed={themeVariant === 'light'}
                  onClick={() => setThemeVariant('light')}
                >
                  <span className="theme-chip-dot" style={{ background: '#f3f0e9' }} />
                  <span>Light</span>
                </button>
              </div>

              <div className="real-custom-shot-wrap">
                <img
                  src={
                    themeVariant === 'dark'
                      ? '/media/screens/product-customisation.webp'
                      : '/media/screens/custom-light.png'
                  }
                  alt={`Bread Clip Customisation studio (${themeVariant} theme)`}
                  className="real-custom-shot"
                  width={themeVariant === 'dark' ? 1444 : 1920}
                  height={themeVariant === 'dark' ? 931 : 1040}
                  loading="lazy"
                />
              </div>
            </div>
          </article>
        </div>

        <details className="recorder-details" onToggle={(event) => setControlsOpen(event.currentTarget.open)}>
          <summary>Try the recorder controls</summary>
          <div className="recorder-grid">

            <article className="bento-card">
              <div className="bento-head">
                <span className="bento-icon-badge badge-bread">
                  <History size={17} />
                </span>
                <div>
                  <h3 className="h4-card">The moment already happened. You can still save it.</h3>
                  <p className="bento-desc">
                    Bread Clip maintains a rolling buffer of ~3-second segments in the background. Pick your window and remux the last moments straight to MP4.
                  </p>
                </div>
              </div>

              <div className="bento-widget">
                <div className="replay-widget-top">
                  <div className="replay-dur-pills">
                    {[30, 60, 120, 300].map((sec) => (
                      <button
                        key={sec}
                        type="button"
                        className={`mini-pill ${replaySec === sec ? 'is-active' : ''}`}
                        onClick={() => setReplaySec(sec)}
                      >
                        {sec >= 60 ? `${sec / 60}m` : `${sec}s`}
                      </button>
                    ))}
                  </div>
                  <button
                    type="button"
                    className="btn-pill btn-pill-sm btn-bread"
                    onClick={triggerReplaySave}
                  >
                    <span>Save Clip (Alt+S)</span>
                  </button>
                </div>

                <div className="buffer-track-wrap">
                  <div className="buffer-segments" aria-label="Illustrative rolling replay buffer segments">
                    {Array.from({ length: 12 }).map((_, idx) => {
                      const inWindow = idx >= 12 - Math.max(3, Math.round(replaySec / 30) * 2);
                      return (
                        <span
                          key={idx}
                          className={`buffer-seg ${inWindow ? 'is-buffered' : ''} ${
                            extracting && inWindow ? 'is-extracting' : ''
                          }`}
                        />
                      );
                    })}
                  </div>
                  <div className="buffer-meta-row">
                    <span>Rolling buffer · {replaySec >= 60 ? `${replaySec / 60} min` : `${replaySec}s`} retained</span>
                    <span className={savedNotice ? 'text-green' : ''}>
                      {extracting
                        ? 'Remuxing buffered segments...'
                        : savedNotice
                          ? 'Saved Clip_2026-12-03.mp4'
                          : 'No re-encoding on save'}
                    </span>
                  </div>
                </div>
              </div>
            </article>

            <article className="bento-card">
              <div className="bento-head">
                <span className="bento-icon-badge badge-blue">
                  <Sliders size={17} />
                </span>
                <div>
                  <h3 className="h4-card">Your gameplay, captured your way.</h3>
                  <p className="bento-desc">
                    Choose from Compact 720p up to Ultra 4K profiles and frame rates from 30 to 240 FPS.
                  </p>
                </div>
              </div>

              <div className="bento-widget">
                <div className="quality-readout">
                  <div>
                    <div className="quality-big">{activeQuality.resolution}</div>
                    <div className="quality-sub">
                      {activeQuality.label} · {activeQuality.bitrateMbps} Mb/s
                    </div>
                  </div>
                  <div className="quality-fps-pill">{activeFps} FPS</div>
                </div>

                <div className="pill-row">
                  {QUALITY_PROFILES.map((p, i) => (
                    <button
                      key={p.id}
                      type="button"
                      className={`mini-pill ${qualityIdx === i ? 'is-active' : ''}`}
                      onClick={() => setQualityIdx(i)}
                    >
                      {p.label}
                    </button>
                  ))}
                </div>

                <div className="pill-row">
                  {FPS_OPTIONS.map((f, i) => (
                    <button
                      key={f}
                      type="button"
                      className={`mini-pill ${fpsIdx === i ? 'is-active' : ''}`}
                      onClick={() => setFpsIdx(i)}
                    >
                      {f}
                    </button>
                  ))}
                </div>
              </div>
            </article>

            <article className="bento-card">
              <div className="bento-head">
                <span className="bento-icon-badge badge-green">
                  <Gamepad2 size={17} />
                </span>
                <div>
                  <h3 className="h4-card">Gameplay comes first.</h3>
                  <p className="bento-desc">
                    Opt-in Gaming Mode detects focus changes and pauses background thumbnails, charts, and decorative motion.
                  </p>
                </div>
              </div>

              <div className="bento-widget">
                <div className="gaming-toggle-row">
                  <span className="widget-row-label">Gaming Mode</span>
                  <button
                    type="button"
                    role="switch"
                    aria-checked={gamingMode}
                    className={`ios-switch ${gamingMode ? 'is-on' : ''}`}
                    onClick={() => setGamingMode((v) => !v)}
                  >
                    <span className="ios-switch-thumb" />
                  </button>
                </div>

                <div className="gaming-state-list">
                  <div className="gaming-state-item">
                    <span>Background thumbnails</span>
                    <span className={`state-tag ${gamingMode ? 'tag-paused' : 'tag-active'}`}>
                      {gamingMode ? 'Paused' : 'Active'}
                    </span>
                  </div>
                  <div className="gaming-state-item">
                    <span>Live UI charts</span>
                    <span className={`state-tag ${gamingMode ? 'tag-paused' : 'tag-active'}`}>
                      {gamingMode ? 'Paused' : 'Sampling'}
                    </span>
                  </div>
                  <div className="gaming-state-item">
                    <span>Replay buffer &amp; hotkey</span>
                    <span className="state-tag tag-active">Always ready</span>
                  </div>
                </div>
              </div>
            </article>

            <article className="bento-card">
              <div className="bento-head">
                <span className="bento-icon-badge badge-amber">
                  <Activity size={17} />
                </span>
                <div>
                  <h3 className="h4-card">Know how your capture is performing.</h3>
                  <p className="bento-desc">
                    Bounded GPU queues, encoder path status, and drop counters stay inspectable at a glance.
                  </p>
                </div>
              </div>

              <div className="bento-widget">
                <div className="health-head-row">
                  <span className="health-live-badge">Direct NVENC</span>
                  <span className="demo-data-note">Demonstration data</span>
                </div>

                <div className="health-grid">
                  <div className="health-cell">
                    <span className="health-k">Frame queue</span>
                    <span className="health-v mono">{sampleQueue} / 3 max</span>
                  </div>
                  <div className="health-cell">
                    <span className="health-k">Dropped frames</span>
                    <span className="health-v mono text-green">0</span>
                  </div>
                  <div className="health-cell">
                    <span className="health-k">Interval</span>
                    <span className="health-v mono">{sampleFrameMs} ms</span>
                  </div>
                  <div className="health-cell">
                    <span className="health-k">Unfinished enc.</span>
                    <span className="health-v mono">1 / 2 max</span>
                  </div>
                </div>
              </div>
            </article>

            <article className="bento-card">
              <div className="bento-head">
                <span className="bento-icon-badge badge-red">
                  <Volume2 size={17} />
                </span>
                <div>
                  <h3 className="h4-card">Every sound, in your control.</h3>
                  <p className="bento-desc">
                    Separate game, microphone, and Discord audio tracks with 0–200% recording gain.
                  </p>
                </div>
              </div>

              <div className="bento-widget">
                <div className="audio-head-row">
                  <span className="widget-row-label">Multi-track mixer</span>
                  <span className="upcoming-pill">Audio Studio · In development</span>
                </div>

                <div className="audio-slider-stack">
                  <div className="audio-track">
                    <span className="audio-lbl">Game</span>
                    <input
                      type="range"
                      min={0}
                      max={200}
                      value={gameVol}
                      onChange={(e) => setGameVol(Number(e.target.value))}
                      aria-label="Game audio volume"
                    />
                    <span className="audio-pct mono">{gameVol}%</span>
                  </div>

                  <div className="audio-track">
                    <button
                      type="button"
                      className="audio-mute-btn"
                      onClick={() => setMicMuted((m) => !m)}
                      aria-label={micMuted ? 'Unmute mic' : 'Mute mic'}
                    >
                      {micMuted ? <VolumeX size={13} /> : <Volume2 size={13} />}
                      <span>Mic</span>
                    </button>
                    <input
                      type="range"
                      min={0}
                      max={200}
                      value={micMuted ? 0 : micVol}
                      onChange={(e) => {
                        setMicMuted(false);
                        setMicVol(Number(e.target.value));
                      }}
                      aria-label="Microphone volume"
                    />
                    <span className="audio-pct mono">{micMuted ? '0%' : `${micVol}%`}</span>
                  </div>

                  <div className="audio-track">
                    <span className="audio-lbl">Discord</span>
                    <input
                      type="range"
                      min={0}
                      max={200}
                      value={discordVol}
                      onChange={(e) => setDiscordVol(Number(e.target.value))}
                      aria-label="Discord audio volume"
                    />
                    <span className="audio-pct mono">{discordVol}%</span>
                  </div>
                </div>
              </div>
            </article>

          </div>
        </details>
      </div>
    </section>
  );
};
