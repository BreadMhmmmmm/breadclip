import React from 'react';
import {
  Clock,
  DownloadCloud,
  HardDrive,
  Keyboard,
  LayoutGrid,
  Mic,
  Monitor,
  Palette,
  Send,
  Sparkles,
} from 'lucide-react';
import './SecondaryFeatures.css';

const SMALL_THINGS = [
  {
    icon: <Keyboard size={18} />,
    title: 'Custom keyboard shortcuts',
    desc: 'Save with Alt+S or quick-save 1–5 minute windows with Ctrl+Alt+F2–F6.',
  },
  {
    icon: <Palette size={18} />,
    title: 'Light and dark themes',
    desc: '14 built-in themes from Night toast and OLED to Daylight and Canvas.',
  },
  {
    icon: <Clock size={18} />,
    title: 'Configurable replay duration',
    desc: 'Dial your rolling buffer anywhere from 1 second up to 24 hours.',
  },
  {
    icon: <Monitor size={18} />,
    title: 'Multiple monitor support',
    desc: 'Record a single display, custom multi-screen setups, or a target game window.',
  },
  {
    icon: <Mic size={18} />,
    title: 'Audio device selection',
    desc: 'Pick your exact microphone endpoint alongside game and Discord tracks.',
  },
  {
    icon: <HardDrive size={18} />,
    title: 'Storage management',
    desc: 'Live disk bar, custom clip folder, and Recycle Bin deletion right inside Clips.',
  },
  {
    icon: <Send size={18} />,
    title: 'Quick clip sharing',
    desc: 'Trim, crop, and compress exports to 19.5 MB for instant Discord uploads.',
  },
  {
    icon: <DownloadCloud size={18} />,
    title: 'Automatic updates',
    desc: 'SHA-256 verified GitHub release updater with automatic rollback safety.',
  },
  {
    icon: <LayoutGrid size={18} />,
    title: 'Customisable widget layouts',
    desc: 'Reorder and toggle Home dashboard cards to keep what you check most on top.',
  },
  {
    icon: <Sparkles size={18} />,
    title: 'Optional bread mascot',
    desc: 'Opt-in Desktop Companion that stays hidden from capture and celebrates saves.',
  },
];

export const SecondaryFeatures: React.FC = () => (
  <section className="section-block">
    <div className="container">
      <div className="section-header">
        <h2 className="h2-section">Also built in</h2>
      </div>

      <div className="small-things-grid">
        {SMALL_THINGS.map((item) => (
          <div className="small-thing-item" key={item.title}>
            <div className="small-thing-icon">{item.icon}</div>
            <h3 className="small-thing-title">{item.title}</h3>
            <p className="small-thing-desc">{item.desc}</p>
          </div>
        ))}
      </div>
    </div>
  </section>
);
