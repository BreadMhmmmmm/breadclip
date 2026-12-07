import React from 'react';
import { Download } from 'lucide-react';
import { GITHUB_ISSUES_PAGE, GITHUB_REPO, ReleaseEntry } from '../data/releases';
import { BrandMark } from './BrandMark';
import { RoutePath } from './Navbar';
import './Footer.css';

interface FooterProps {
  release: ReleaseEntry;
  onNavigate: (path: RoutePath, hash?: string) => void;
  onDownload: () => void;
}

export const Footer: React.FC<FooterProps> = ({ release, onNavigate, onDownload }) => (
  <footer className="site-footer">
    <div className="container">
      <div className="footer-top">
        <div className="footer-brand-col">
          <a
            href="/"
            className="nav-brand"
            onClick={(e) => {
              e.preventDefault();
              onNavigate('/');
            }}
          >
            <span className="nav-logo-badge">
              <BrandMark size={18} color="#0f1011" />
            </span>
            <span className="nav-wordmark">Bread Clip</span>
          </a>
          <p className="footer-tagline">Bread Clip. Capture the good stuff.</p>
          <button type="button" className="btn-pill btn-pill-sm btn-primary-light" onClick={onDownload}>
            <Download size={14} />
            <span>Download for Windows</span>
          </button>
        </div>

        <div className="footer-cols">
          <div className="footer-col">
            <h5 className="footer-col-title">Product</h5>
            <a
              href="/#features"
              onClick={(e) => {
                e.preventDefault();
                onNavigate('/', 'features');
              }}
            >
              Features
            </a>
            <a
              href="/#performance"
              onClick={(e) => {
                e.preventDefault();
                onNavigate('/', 'performance');
              }}
            >
              Performance
            </a>
            <a
              href="/#compare"
              onClick={(e) => {
                e.preventDefault();
                onNavigate('/', 'compare');
              }}
            >
              Compare
            </a>
            <a
              href="/download"
              onClick={(e) => {
                e.preventDefault();
                onNavigate('/download');
              }}
            >
              Download
            </a>
          </div>

          <div className="footer-col">
            <h5 className="footer-col-title">Support</h5>
            <a
              href="/#faq"
              onClick={(e) => {
                e.preventDefault();
                onNavigate('/', 'faq');
              }}
            >
              FAQ
            </a>
            <a
              href="/changelog"
              onClick={(e) => {
                e.preventDefault();
                onNavigate('/changelog');
              }}
            >
              Changelog
            </a>
            <a href="/contact" onClick={(event) => { event.preventDefault(); onNavigate('/contact'); }}>Contact</a>
            <a href={GITHUB_ISSUES_PAGE} target="_blank" rel="noreferrer">
              Report a bug
            </a>
            <a href={`https://github.com/${GITHUB_REPO}`} target="_blank" rel="noreferrer">
              GitHub
            </a>
          </div>

          <div className="footer-col">
            <h5 className="footer-col-title">Legal</h5>
            <a
              href="/privacy"
              onClick={(e) => {
                e.preventDefault();
                onNavigate('/privacy');
              }}
            >
              Privacy policy
            </a>
            <a
              href="/terms"
              onClick={(e) => {
                e.preventDefault();
                onNavigate('/terms');
              }}
            >
              Terms of use
            </a>
          </div>
        </div>
      </div>

      <div className="footer-bottom">
        <span>© {new Date().getFullYear()} Bread Clip. Built for Windows 11.</span>
        <span>
          Version {release.version} · {release.fileSizeLabel} · Local-only
        </span>
      </div>
    </div>
  </footer>
);
