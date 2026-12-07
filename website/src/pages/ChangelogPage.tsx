import React from 'react';
import { AlertCircle, ArrowUpRight, Download, RefreshCw } from 'lucide-react';
import { GITHUB_RELEASES_PAGE, ReleaseEntry } from '../data/releases';
import './Subpages.css';

interface ChangelogPageProps {
  releases: ReleaseEntry[];
  loading: boolean;
  error: string | null;
  onRetry: () => void;
}

export const ChangelogPage: React.FC<ChangelogPageProps> = ({
  releases,
  loading,
  error,
  onRetry,
}) => (
  <main className="subpage-main">
    <div className="container-narrow">
      <div className="subpage-header">
        <span className="subpage-eyebrow">Release history</span>
        <h1 className="h1-display">What’s new in Bread Clip.</h1>
        <p className="lead-copy">
          Release notes pulled directly from GitHub Releases, including portable Windows x64 downloads.
        </p>
      </div>

      {error && (
        <div className="changelog-banner" role="status">
          <AlertCircle size={16} />
          <span>Showing cached release summary ({error}).</span>
          <button type="button" className="mini-pill" onClick={onRetry}>
            <RefreshCw size={12} /> Retry
          </button>
        </div>
      )}

      {loading ? (
        <div className="changelog-stack">
          {[0, 1, 2].map((i) => (
            <div key={i} className="changelog-card is-skeleton">
              <div className="skeleton-line w-30" />
              <div className="skeleton-line w-60" />
              <div className="skeleton-line w-90" />
            </div>
          ))}
        </div>
      ) : (
        <div className="changelog-stack">
          {releases.map((rel, idx) => (
            <article key={rel.tag} className="changelog-card">
              <div className="changelog-meta-col">
                <span className={`version-pill ${idx === 0 ? 'is-latest' : ''}`}>
                  {rel.version}
                </span>
                <span className="changelog-date">{rel.formattedDate}</span>
                <span className="changelog-size mono">{rel.fileSizeLabel}</span>
              </div>

              <div className="changelog-body-col">
                <h2 className="changelog-title">{rel.title}</h2>
                <p className="changelog-summary">{rel.summary}</p>

                {rel.features.length > 0 && (
                  <div className="changelog-group">
                    <h3>New features</h3>
                    <ul>
                      {rel.features.map((item) => (
                        <li key={item}>{item}</li>
                      ))}
                    </ul>
                  </div>
                )}

                {rel.improvements.length > 0 && (
                  <div className="changelog-group">
                    <h3>Improvements</h3>
                    <ul>
                      {rel.improvements.map((item) => (
                        <li key={item}>{item}</li>
                      ))}
                    </ul>
                  </div>
                )}

                {rel.fixes.length > 0 && (
                  <div className="changelog-group">
                    <h3>Bug fixes</h3>
                    <ul>
                      {rel.fixes.map((item) => (
                        <li key={item}>{item}</li>
                      ))}
                    </ul>
                  </div>
                )}

                <div className="changelog-actions">
                  <a
                    href={rel.downloadUrl}
                    className="btn-pill btn-pill-sm btn-primary-light"
                    download
                  >
                    <Download size={14} />
                    <span>BreadClip-win-x64.zip</span>
                  </a>
                  <a
                    href={rel.htmlUrl}
                    className="btn-pill btn-pill-sm btn-secondary-glass"
                    target="_blank"
                    rel="noreferrer"
                  >
                    <span>GitHub release</span>
                    <ArrowUpRight size={14} />
                  </a>
                </div>
              </div>
            </article>
          ))}
        </div>
      )}

      <div className="changelog-footer-link">
        <a href={GITHUB_RELEASES_PAGE} target="_blank" rel="noreferrer">
          View all releases on GitHub <ArrowUpRight size={14} />
        </a>
      </div>
    </div>
  </main>
);
