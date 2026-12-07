import React from 'react';
import { ArrowRight, Download } from 'lucide-react';
import { ReleaseEntry } from '../data/releases';
import { BrandMark, BreadMascot } from './BrandMark';
import { RoutePath } from './Navbar';
import './FinalCta.css';

interface FinalCtaProps {
  release: ReleaseEntry;
  onDownload: () => void;
  onNavigate: (path: RoutePath) => void;
}

export const FinalCta: React.FC<FinalCtaProps> = ({ release, onDownload, onNavigate }) => (
  <section className="section-block final-cta-section">
    <div className="container">
      <div className="final-cta-card">
        <div className="final-cta-content">
          <div className="final-cta-icon-row">
            <span className="final-cta-logo">
              <BrandMark size={28} color="#0f1011" />
            </span>
            <BreadMascot size={36} tooltip="Ready when you are" />
          </div>

          <h2 className="h2-section final-cta-title">Your next great clip<br /> starts here.</h2>
          <p className="lead-copy final-cta-sub">
            Capture the plays worth remembering. Get back to the game.
          </p>

          <div className="final-cta-buttons">
            <button type="button" className="btn-pill btn-primary-light" onClick={onDownload}>
              <Download size={16} strokeWidth={2.1} />
              <span>Download Bread Clip</span>
            </button>
            <button
              type="button"
              className="btn-pill btn-secondary-glass"
              onClick={() => onNavigate('/changelog')}
            >
              <span>View changelog</span>
              <ArrowRight size={15} />
            </button>
          </div>

          <img className="showcase-image final-preview" src="/media/screens/product-clips.webp" width={1444} height={931} loading="lazy" alt="Saved clips in Bread Clip" />

          <p className="final-cta-meta">
            Portable {release.version} · {release.fileSizeLabel} · Windows 11 22H2 and later (x64 portable)
          </p>
        </div>
      </div>
    </div>
  </section>
);
