import React, { useCallback, useEffect, useState } from 'react';
import { CompareSection } from './components/CompareSection';
import { FaqSection } from './components/FaqSection';
import { FeatureBento } from './components/FeatureBento';
import { FinalCta } from './components/FinalCta';
import { Footer } from './components/Footer';
import { Hero } from './components/Hero';
import { Navbar, RoutePath } from './components/Navbar';
import { PerformanceSection } from './components/PerformanceSection';
import { ReplayDemo } from './components/ReplayDemo';
import { HowItWorks, Workflow } from './components/HowItWorks';
import { GITHUB_ISSUES_PAGE, FALLBACK_LATEST_RELEASE, ReleaseEntry, fetchReleases } from './data/releases';
import { ChangelogPage } from './pages/ChangelogPage';
import { DownloadPage } from './pages/DownloadPage';
import { LegalPage } from './pages/LegalPage';

function parsePathname(pathname: string): RoutePath {
  if (pathname === '/contact') return '/contact';
  if (pathname === '/changelog') return '/changelog';
  if (pathname === '/download') return '/download';
  if (pathname === '/privacy') return '/privacy';
  if (pathname === '/terms') return '/terms';
  return '/';
}

export const App: React.FC = () => {
  const [route, setRoute] = useState<RoutePath>(() => parsePathname(window.location.pathname));
  const [releases, setReleases] = useState<ReleaseEntry[]>([FALLBACK_LATEST_RELEASE]);
  const [loadingReleases, setLoadingReleases] = useState(true);
  const [releaseError, setReleaseError] = useState<string | null>(null);

  const loadReleases = useCallback(async () => {
    setLoadingReleases(true);
    const result = await fetchReleases();
    setReleases(result.releases);
    setReleaseError(result.error);
    setLoadingReleases(false);
  }, []);

  useEffect(() => {
    loadReleases();
  }, [loadReleases]);

  useEffect(() => {
    const onPopState = () => {
      setRoute(parsePathname(window.location.pathname));
    };
    window.addEventListener('popstate', onPopState);
    return () => window.removeEventListener('popstate', onPopState);
  }, []);

  const navigate = useCallback((path: RoutePath, hash?: string) => {
    const nextUrl = hash ? `${path === '/' ? '' : path}#${hash}` : path;
    if (window.location.pathname + window.location.hash !== nextUrl) {
      window.history.pushState({}, '', nextUrl || '/');
    }
    setRoute(path);

    const behavior = window.matchMedia('(prefers-reduced-motion: reduce)').matches ? 'instant' : 'smooth';
    if (hash) {
      window.setTimeout(() => {
        const el = document.getElementById(hash);
        if (el) {
          el.scrollIntoView({ behavior, block: 'start' });
        }
      }, 40);
    } else {
      window.scrollTo({ top: 0, behavior });
    }
  }, []);

  const latestRelease = releases[0] || FALLBACK_LATEST_RELEASE;

  const downloadRelease = releases.find((release) => release.stable) || latestRelease;

  const handleDownload = useCallback(() => {
    const anchor = document.createElement('a');
    anchor.href = downloadRelease.downloadUrl;
    anchor.download = 'BreadClip-win-x64.zip';
    anchor.rel = 'noopener noreferrer';
    document.body.appendChild(anchor);
    anchor.click();
    document.body.removeChild(anchor);
    navigate('/download');
  }, [downloadRelease.downloadUrl, navigate]);

  return (
    <div className="app-shell">
      <Navbar route={route} onNavigate={navigate} onDownload={handleDownload} />

      {route === '/' && (
        <main>
          <Hero release={latestRelease} onDownload={handleDownload} onNavigate={navigate} />
          <HowItWorks />
          <ReplayDemo />
          <FeatureBento />
          <PerformanceSection />
          <CompareSection />
          <Workflow />
          <FaqSection />
          <FinalCta release={downloadRelease} onDownload={handleDownload} onNavigate={navigate} />
        </main>
      )}

      {route === '/changelog' && (
        <ChangelogPage
          releases={releases}
          loading={loadingReleases}
          error={releaseError}
          onRetry={loadReleases}
        />
      )}

      {route === '/download' && (
        <DownloadPage release={downloadRelease} onNavigate={navigate} />
      )}

      {route === '/contact' && (
        <main className="subpage-main">
          <div className="container-narrow">
            <div className="subpage-header">
              <h1 className="h1-display">Contact Bread Clip</h1>
              <p className="lead-copy">Report a bug or request a feature on the official Bread Clip GitHub repository.</p>
              <a className="btn-pill btn-bread" href={GITHUB_ISSUES_PAGE}>Open GitHub Issues</a>
            </div>
          </div>
        </main>
      )}

      {route === '/privacy' && <LegalPage kind="privacy" />}
      {route === '/terms' && <LegalPage kind="terms" />}

      <Footer release={latestRelease} onNavigate={navigate} onDownload={handleDownload} />
    </div>
  );
};

export default App;
