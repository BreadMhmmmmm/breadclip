import React, { useEffect, useState } from 'react';
import { Bell, CheckCircle2, Film, Play, RotateCcw, Sparkles } from 'lucide-react';
import './ReplayDemo.css';

type DemoStep = 1 | 2 | 3;

export const ReplayDemo: React.FC = () => {
  const [duration, setDuration] = useState(60);
  const [playing, setPlaying] = useState(false);
  const [step, setStep] = useState<DemoStep>(1);
  const [bufferPos, setBufferPos] = useState(48);
  const [savedCount, setSavedCount] = useState(1);

  useEffect(() => {
    if (!playing) return;
    const interval = window.setInterval(() => {
      setBufferPos((p) => (p >= 96 ? 24 : p + 3));
    }, 350);
    return () => window.clearInterval(interval);
  }, [playing]);

  const handleStepSelect = (next: DemoStep) => {
    setStep(next);
    if (next === 3) {
      setSavedCount((c) => c + 1);
    }
  };

  const handleSaveTrigger = () => {
    setStep(3);
    setSavedCount((c) => c + 1);
  };

  const handleReset = () => {
    setStep(1);
    setBufferPos(44);
  };

  return (
    <section id="instant-replay" className="section-block replay-demo-section">
      <div className="container">
        <div className="replay-split">
          <div className="replay-editorial">
            <p className="section-label">Instant Replay</p>
            <h2 className="h2-section">The moment already happened.<br /><span>You can still save it.</span></h2>
            <p className="lead-copy">
              Instant Replay keeps a rolling buffer. Choose how much footage to keep, then press Alt+S to save it.
            </p>

            <div className="replay-steps-list">
              <button
                type="button"
                className={`replay-step-btn ${step === 1 ? 'is-active' : ''}`}
                onClick={() => handleStepSelect(1)}
              >
                <span className="step-num mono">01</span>
                <div>
                  <div className="step-title">Play while the buffer rolls</div>
                  <div className="step-sub">
                    GPU-resident capture keeps ~3-second segments rotating in the background with minimal overhead.
                  </div>
                </div>
              </button>

              <button
                type="button"
                className={`replay-step-btn ${step === 2 ? 'is-active' : ''}`}
                onClick={() => handleStepSelect(2)}
              >
                <span className="step-num mono">02</span>
                <div>
                  <div className="step-title">A memorable play happens</div>
                  <div className="step-sub">
                    No need to alt-tab or fumble with overlays while the round finishes.
                  </div>
                </div>
              </button>

              <button
                type="button"
                className={`replay-step-btn ${step === 3 ? 'is-active' : ''}`}
                onClick={() => handleStepSelect(3)}
              >
                <span className="step-num mono">03</span>
                <div>
                  <div className="step-title">Press Alt+S to save instantly</div>
                  <div className="step-sub">
                    The Edge Tab confirms the save and your clip appears in your local library ready to trim or share.
                  </div>
                </div>
              </button>
            </div>
          </div>
          <div className="replay-showcase-frame">
            <div className="replay-showcase-card">
              <div className="replay-game-viewport">
                <div className="replay-game-hud">
                  <span className="hud-live">
                    Recorded in Bread Clip
                  </span>
                  <span className="hud-keycap">
                    <kbd>Alt</kbd> + <kbd>S</kbd>
                  </span>
                </div>

                {/* Real recorded gameplay clip */}
                <div className={`replay-scene replay-video-scene ${step === 2 ? 'is-highlight' : ''} ${step === 3 ? 'is-saved' : ''}`}>
                  <video
                    className="replay-video-el"
                    src="/media/videos/gameplay-1.mp4"
                    onPlay={() => setPlaying(true)}
                    onPause={() => setPlaying(false)}
                    onEnded={() => setPlaying(false)}
                    controls
                    preload="none"
                    poster="/media/videos/gameplay-1.jpg"
                    muted
                    playsInline
                  />
                  <div className="replay-video-scrim" aria-hidden="true" />

                  <div className="scene-reticle">
                    {step === 1 && (
                      <span className="video-pill-status">Simulation · rolling 3 s segments</span>
                    )}
                    {step === 2 && (
                      <span className="video-pill-status highlight-call">
                        <Sparkles size={14} /> Highlight moment just occurred!
                      </span>
                    )}
                    {step === 3 && (
                      <span className="video-pill-status saved-call">
                        <CheckCircle2 size={15} /> Simulated save · last {duration} s
                      </span>
                    )}
                  </div>

                  {step === 3 && (
                    <div className="edge-tab-toast" role="status">
                      <Bell size={13} />
                      <img className="save-mascot" src="/assets/bread-mascot.png" alt="" width={20} height={20} />
                      <span>Bread Clip · Saved Replay_{savedCount}.mp4</span>
                    </div>
                  )}
                </div>

                {/* Animated Timeline */}
                <div className="replay-timeline-box">
                  <div className="timeline-track">
                    <div
                      className="timeline-buffer-fill"
                      style={{ transform: `scaleX(${bufferPos / 100})` }}
                    />
                    {step >= 2 && (
                      <div
                        className="timeline-highlight-window"
                        style={{ left: `${Math.max(12, bufferPos - 26)}%`, width: '26%' }}
                      />
                    )}
                  </div>
                  <div className="timeline-labels mono">
                    <span>−{duration} s</span>
                    <span>{step === 3 ? 'Extracted clip' : 'Rolling buffer'}</span>
                    <span>Now</span>
                  </div>
                </div>
              </div>

              {/* Saved Clip Library Strip */}
              <div className="replay-library-strip">
                <div className="strip-label">
                  <Film size={14} />
                  <span>Clip library</span>
                </div>
                <div className="strip-items">
                  <div className={`strip-clip ${step === 3 ? 'is-newly-added' : ''}`}>
                    <Play size={12} fill="currentColor" />
                    <span>
                      {step === 3 ? `Replay_${savedCount}.mp4` : 'Edit-20261115.mp4'}
                    </span>
                    <span className="mono">{step === 3 ? duration + ' s' : '1:00'}</span>
                  </div>
                </div>
              </div>

              <div className="replay-action-bar">
                <label className="replay-select">
                  Replay length
                  <select value={duration} onChange={(event) => { setDuration(Number(event.target.value)); handleReset(); }}>
                    <option value={30}>30 seconds</option>
                    <option value={60}>1 minute</option>
                    <option value={120}>2 minutes</option>
                  </select>
                </label>
                <button
                  type="button"
                  className="btn-pill btn-pill-sm btn-bread"
                  onClick={handleSaveTrigger}
                >
                  <span>Simulate Alt + S</span>
                </button>
                <button
                  type="button"
                  className="btn-pill btn-pill-sm btn-secondary-glass"
                  onClick={handleReset}
                >
                  <RotateCcw size={13} />
                  <span>Replay</span>
                </button>
              </div>
            </div>
          </div>
        </div>
      </div>
    </section>
  );
};
