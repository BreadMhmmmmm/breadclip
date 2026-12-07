import React, { useState } from 'react';
import { ArrowRight, Menu, X } from 'lucide-react';
import { BrandMark } from './BrandMark';
import './Navbar.css';

export type RoutePath = '/' | '/changelog' | '/download' | '/privacy' | '/terms' | '/contact';

interface NavbarProps {
  route: RoutePath;
  onNavigate: (path: RoutePath, hash?: string) => void;
  onDownload: () => void;
}

export const Navbar: React.FC<NavbarProps> = ({ route, onNavigate, onDownload }) => {
  const [mobileOpen, setMobileOpen] = useState(false);

  const handleLink = (path: RoutePath, hash?: string) => {
    setMobileOpen(false);
    onNavigate(path, hash);
  };

  const links = [
    { label: 'Home', hash: undefined },
    { label: 'Features', hash: 'features' },
    { label: 'Performance', hash: 'performance' },
    { label: 'Compare', hash: 'compare' },
  ];

  const renderLinks = () => links.map(({label, hash}) => (
    <a
      key={label}
      href={hash ? '/#' + hash : '/'}
      className="nav-link"
      aria-current={route === '/' && !hash && !window.location.hash ? 'page' : undefined}
      onClick={(event) => { event.preventDefault(); handleLink('/', hash); }}
    >
      {label}
    </a>
  ));

  return (
    <header className="nav-header">
      <div className="nav-inner">
        <a
          href="/"
          className="nav-brand"
          onClick={(e) => {
            e.preventDefault();
            handleLink('/');
          }}
        >
          <span className="nav-logo-badge">
            <BrandMark size={18} color="#0f1011" />
          </span>
          <span className="nav-wordmark">Bread Clip</span>
        </a>

        <nav className="nav-links" aria-label="Primary navigation">{renderLinks()}</nav>

        <div className="nav-actions">
          <button
            type="button"
            className="btn-pill btn-pill-sm btn-primary-light nav-cta"
            onClick={() => {
              setMobileOpen(false);
              onDownload();
            }}
          >
            <span>Download</span>
            <ArrowRight size={15} strokeWidth={2.2} />
          </button>

          <button
            type="button"
            className="nav-mobile-toggle"
            aria-label={mobileOpen ? 'Close menu' : 'Open menu'}
            aria-expanded={mobileOpen}
            onClick={() => setMobileOpen((prev) => !prev)}
          >
            {mobileOpen ? <X size={18} /> : <Menu size={18} />}
          </button>
        </div>
      </div>

      <div className="nav-hairline" aria-hidden="true" />

      {mobileOpen && (
        <div className="nav-mobile-drawer">
          {renderLinks()}
          <button
            type="button"
            className="btn-pill btn-primary-light"
            style={{ width: '100%', marginTop: 8 }}
            onClick={() => {
              setMobileOpen(false);
              onDownload();
            }}
          >
            <span>Download for Windows</span>
            <ArrowRight size={15} />
          </button>
        </div>
      )}
    </header>
  );
};
