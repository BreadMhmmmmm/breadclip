import React, { useState } from 'react';
import {
  Check,
  Film,
  Home,
  Moon,
  Palette,
  Scissors,
  Settings,
  Sparkles,
  Sun,
} from 'lucide-react';
import { BreadMascot } from './BrandMark';
import './AppPreview.css';

type ScreenId = 'home' | 'clips' | 'editor' | 'settings' | 'customisation' | 'pets';

interface ScreenSpec {
  id: ScreenId;
  label: string;
  caption: string;
  darkSrc: string;
  lightSrc?: string;
  icon: React.ReactNode;
}

const SCREENS: ScreenSpec[] = [
  {
    id: 'home',
    label: 'Home',
    caption: 'Replay controls, quality & FPS dials, recent clips, system telemetry, and audio levels.',
    darkSrc: '/media/screens/home-dark.png',
    lightSrc: '/media/screens/home-light.png',
    icon: <Home size={14} />,
  },
  {
    id: 'clips',
    label: 'Clips',
    caption: 'Search, sort, filter by game, hover to autoplay, or manage local storage.',
    darkSrc: '/media/screens/clips-dark.png',
    lightSrc: '/media/screens/clips-light.png',
    icon: <Film size={14} />,
  },
  {
    id: 'editor',
    label: 'Editor',
    caption: '100-step undo/redo timeline with trim, crop, zoom keyframes, speed lanes, and Discord compression.',
    darkSrc: '/media/screens/editor-dark.png',
    icon: <Scissors size={14} />,
  },
  {
    id: 'settings',
    label: 'Settings',
    caption: 'Global hotkeys, capture display selection, Gaming Mode, audio endpoints, and storage paths.',
    darkSrc: '/media/screens/settings-dark.png',
    lightSrc: '/media/screens/settings-light.png',
    icon: <Settings size={14} />,
  },
  {
    id: 'customisation',
    label: 'Customisation',
    caption: '14 built-in dark and light atmospheres, custom typefaces, and Home widget layouts.',
    darkSrc: '/media/screens/custom-dark.png',
    lightSrc: '/media/screens/custom-light.png',
    icon: <Palette size={14} />,
  },
  {
    id: 'pets',
    label: 'Indicator & Pets',
    caption: '16 Edge Tab styles, 18 colour palettes, placement controls, and opt-in Desktop Companion.',
    darkSrc: '/media/screens/pets-dark.png',
    icon: <Sparkles size={14} />,
  },
];

export const AppPreview: React.FC = () => {
  const [activeId, setActiveId] = useState<ScreenId>('home');
  const [mode, setMode] = useState<'dark' | 'light'>('dark');
  const [saveToast, setSaveToast] = useState<string | null>(null);
  const [mascotMood, setMascotMood] = useState<'idle' | 'happy'>('idle');
  const [clipCounter, setClipCounter] = useState(1);

  const activeScreen = SCREENS.find((s) => s.id === activeId) || SCREENS[0];
  const hasLightVariant = Boolean(activeScreen.lightSrc);
  const imageSrc =
    mode === 'light' && activeScreen.lightSrc ? activeScreen.lightSrc : activeScreen.darkSrc;

  const triggerSimulatedSave = () => {
    const next = clipCounter;
    setClipCounter((c) => c + 1);
    setSaveToast(`Saved Replay_${next}.mp4 (Alt+S)`);
    setMascotMood('happy');
    window.setTimeout(() => {
      setSaveToast(null);
      setMascotMood('idle');
    }, 2200);
  };

  return (
    <section className="preview-section" aria-label="Real Bread Clip application showcase">
      <div className="preview-stage">
        {/* Top bar: Interactive Showcase Controls & Bread Mascot */}
        <div className="preview-stage-bar">
          <div className="preview-demo-pill">
            <span className="demo-pulse-dot" aria-hidden="true" />
            <span>Actual Bread Clip screenshots · 1920×1040 Windows build</span>
          </div>

          <div className="preview-stage-actions">
            <div className="preview-theme-switch" role="group" aria-label="Screenshot theme">
              <button
                type="button"
                className={`theme-mode-btn ${mode === 'dark' ? 'is-active' : ''}`}
                onClick={() => setMode('dark')}
              >
                <Moon size={12} />
                <span>Dark</span>
              </button>
              <button
                type="button"
                className={`theme-mode-btn ${mode === 'light' ? 'is-active' : ''}`}
                onClick={() => setMode('light')}
                disabled={!hasLightVariant}
                title={hasLightVariant ? 'View Light theme screenshot' : 'Dark screenshot only for this tab'}
              >
                <Sun size={12} />
                <span>Light</span>
              </button>
            </div>

            <button
              type="button"
              className="btn-pill btn-pill-sm btn-bread preview-save-trigger"
              onClick={triggerSimulatedSave}
            >
              <span>Simulate Alt+S</span>
            </button>

            <div className="preview-mascot-dock">
              <BreadMascot
                mood={mascotMood}
                size={36}
                tooltip="Bread Mascot · Click Simulate Alt+S!"
              />
            </div>
          </div>
        </div>

        {/* Pinfold Metallic Hardware Bezel */}
        <div className="preview-bezel-outer">
          <div className="preview-bezel-inner">
            <div className="preview-wallpaper">
              {/* View Switcher Bar */}
              <div className="real-app-chrome">
                <div className="real-app-tabs" role="tablist" aria-label="Bread Clip screens">
                  {SCREENS.map((screen) => (
                    <button
                      key={screen.id}
                      type="button"
                      role="tab"
                      aria-selected={activeId === screen.id}
                      className={`real-app-tab ${activeId === screen.id ? 'is-active' : ''}`}
                      onClick={() => setActiveId(screen.id)}
                    >
                      {screen.icon}
                      <span>{screen.label}</span>
                    </button>
                  ))}
                </div>

                {saveToast && (
                  <div className="bc-save-toast" role="status">
                    <Check size={13} />
                    <span>{saveToast}</span>
                  </div>
                )}
              </div>

              {/* Real Application Screenshot */}
              <div className="real-screen-frame">
                <img
                  key={imageSrc}
                  src={imageSrc}
                  alt={`Bread Clip ${activeScreen.label} screen (${mode} theme)`}
                  className="real-screen-img"
                />
              </div>

              <div className="real-screen-caption">
                <span>{activeScreen.caption}</span>
                {mode === 'light' && !hasLightVariant && (
                  <span className="mono">Showing dark capture for {activeScreen.label}</span>
                )}
              </div>
            </div>
          </div>
        </div>
      </div>
    </section>
  );
};
