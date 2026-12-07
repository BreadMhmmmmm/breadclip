import React, { useEffect, useRef, useState } from 'react';
import { ArrowRight, Check, Copy, Download } from 'lucide-react';
import { ReleaseEntry } from '../data/releases';
import { RoutePath } from './Navbar';
import './Hero.css';

interface HeroProps {
  release: ReleaseEntry;
  onDownload: () => void;
  onNavigate: (path: RoutePath, hash?: string) => void;
}

export const Hero: React.FC<HeroProps> = ({ release, onDownload, onNavigate }) => {
  const [tab, setTab] = useState<'package' | 'sha256'>('package');
  const [copied, setCopied] = useState(false);
  const filmRef = useRef<HTMLVideoElement>(null);

  useEffect(() => {
    const film = filmRef.current;
    if (!film || window.matchMedia('(prefers-reduced-motion: reduce)').matches) return;

    const observer = new IntersectionObserver(([entry]) => {
      if (!entry.isIntersecting || entry.intersectionRatio < 0.16) return;
      observer.disconnect();
      if (film.paused && film.currentTime === 0) void film.play().catch(() => {});
    }, { threshold: 0.16 });

    observer.observe(film);
    return () => observer.disconnect();
  }, []);

  const shaHash = release.sha256 || 'Verify SHA-256 checksum on release';

  const commandText =
    tab === 'package'
      ? `BreadClip-win-x64.zip · ${release.fileSizeLabel} · Portable .NET 10`
      : shaHash;

  const handleCopy = async () => {
    try {
      const valueToCopy = tab === 'package' ? release.downloadUrl : shaHash;
      await navigator.clipboard.writeText(valueToCopy);
      setCopied(true);
      window.setTimeout(() => setCopied(false), 1800);
    } catch {
      // Fallback ignored in restricted environments
    }
  };

  return (
    <section className="hero-section">
      <div className="container">
        <div className="hero-intro">
          <a className="release-announcement" href={release.htmlUrl}>
            <span>Latest release</span> {release.version} <ArrowRight size={14} />
          </a>
          <h1 className="h1-display hero-title">Good plays deserve<br /> <em>good clips.</em></h1>

          <div className="hero-summary">
            <p className="lead-copy">
              Capture your best gaming moments with instant replay, high-quality recording and a beautifully simple interface. Spend more time playing and less time managing your clips.
            </p>
            <div className="hero-cta-row">
              <button type="button" className="btn-pill btn-bread" onClick={onDownload}>
                <Download size={16} />
                Download for Windows
              </button>
              <a
                className="hero-text-link"
                href="#features"
                onClick={(event) => { event.preventDefault(); onNavigate('/', 'features'); }}
              >
                See how it works <ArrowRight size={14} />
              </a>
            </div>
            <p className="hero-meta">Free · Windows 11 22H2+ (x64) · {release.version}</p>
          </div>
        </div>

        <figure className="hero-figure">
          <div className="hero-image-mat">
            <video
              className="hero-film"
              src="/media/videos/bread-clip-valorant.mp4"
              poster="/media/videos/bread-clip-valorant.jpg"
              aria-label="Valorant gameplay with Bread Clip’s recording indicator expanding, then confirming a saved clip"
              width={1280}
              height={720}
              controls
              ref={filmRef}
              muted
              playsInline
              preload="none"
            />
          </div>
          <figcaption className="hero-caption">
            <span>
              Bread Clip recording indicator · <a className="hero-footage-credit" href="https://www.youtube.com/watch?v=0Oqp2yVj6jg">Valorant footage by Rawzu</a>
            </span>
            <a
              className="hero-text-link"
              href="/changelog"
              onClick={(event) => { event.preventDefault(); onNavigate('/changelog'); }}
            >
              {release.version} <ArrowRight size={14} />
            </a>
          </figcaption>
        </figure>

        <details className="release-details">
          <summary>Package and SHA-256</summary>
          <div className="release-toolbar">
            <div className="release-options" role="group" aria-label="Release details">
              <button type="button" aria-pressed={tab === 'package'} onClick={() => { setCopied(false); setTab('package'); }}>Package</button>
              <button type="button" aria-pressed={tab === 'sha256'} onClick={() => { setCopied(false); setTab('sha256'); }}>SHA-256</button>
            </div>
            <button type="button" onClick={handleCopy} disabled={tab === 'sha256' && !release.sha256}
              aria-label={tab === 'package' ? 'Copy download URL' : 'Copy SHA-256 checksum'}>
              {copied ? <Check size={14} /> : <Copy size={14} />}
              {copied ? 'Copied' : 'Copy'}
            </button>
          </div>
          <p className="release-value mono">{commandText}</p>
          {tab === 'sha256' && release.sha256Url && <a className="hero-text-link" href={release.sha256Url}>Checksum file <ArrowRight size={14} /></a>}
        </details>
      </div>
    </section>
  );
};
