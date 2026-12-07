import React, { useState } from 'react';
import { ArrowRight, Check, Copy, Download } from 'lucide-react';
import { ReleaseEntry } from '../data/releases';
import { BrandMark } from '../components/BrandMark';
import { RoutePath } from '../components/Navbar';
import './Subpages.css';

interface DownloadPageProps {
  release: ReleaseEntry;
  onNavigate: (path: RoutePath) => void;
}

export const DownloadPage: React.FC<DownloadPageProps> = ({ release, onNavigate }) => {
  const [copied, setCopied] = useState(false);
  const sha = release.sha256 || null;

  const copySha = async () => {
    if (!sha) return;
    try {
      await navigator.clipboard.writeText(sha);
      setCopied(true);
      window.setTimeout(() => setCopied(false), 1800);
    } catch {
      // Ignore clipboard failure
    }
  };

  return (
    <main className="subpage-main download-subpage">
      <div className="container-narrow download-center">
        <div className="download-icon-badge">
          <BrandMark size={30} color="#0f1011" />
        </div>

        <h1 className="h1-display">Download Bread Clip</h1>
        <p className="lead-copy download-lead">
          Portable self-contained Windows 11 x64 package. No separate .NET runtime or account required.
        </p>

        <div className="download-cta-row">
          <a href={release.downloadUrl} className="btn-pill btn-bread" download>
            <Download size={16} />
            <span>Download BreadClip-win-x64.zip</span>
          </a>
          <button
            type="button"
            className="btn-pill btn-secondary-glass"
            onClick={() => onNavigate('/changelog')}
          >
            <span>Read the changelog</span>
            <ArrowRight size={15} />
          </button>
        </div>

        <div className="download-steps-grid">
          <div className="download-step-card">
            <span className="download-step-num mono">1</span>
            <h3>Extract the portable ZIP</h3>
            <p>
              Unzip <code>BreadClip-win-x64.zip</code> into any folder where you want the app to live.
            </p>
          </div>
          <div className="download-step-card">
            <span className="download-step-num mono">2</span>
            <h3>Launch Bread Clip.exe</h3>
            <p>
              Walk through the quick hardware setup. Your clips stay in <code>%LOCALAPPDATA%\InstantReplay\Clips</code>.
            </p>
          </div>
          <div className="download-step-card">
            <span className="download-step-num mono">3</span>
            <h3>Press Alt+S to save</h3>
            <p>
              Play normally while the buffer rolls, then press <code>Alt+S</code> whenever a play happens.
            </p>
          </div>
        </div>

        <div className="download-checksum-bar mono">
          <span>
            Version {release.version} · {release.fileSizeLabel} · Windows 11 22H2+ x64
          </span>
          {release.sha256Url && <a className="inline-link" href={release.sha256Url}>Checksum file</a>}
          {sha && (
            <button type="button" className="sha-copy-btn" onClick={copySha} aria-label="Copy SHA-256 checksum">
              {copied ? <Check size={12} /> : <Copy size={12} />}
              <span>SHA-256: {sha.slice(0, 12)}…{sha.slice(-8)}</span>
            </button>
          )}
        </div>
      </div>
    </main>
  );
};
