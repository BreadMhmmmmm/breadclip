import React from 'react';
import { GITHUB_ISSUES_PAGE } from '../data/releases';
import './Subpages.css';

interface LegalPageProps {
  kind: 'privacy' | 'terms';
}

export const LegalPage: React.FC<LegalPageProps> = ({ kind }) => {
  const isPrivacy = kind === 'privacy';

  return (
    <main className="subpage-main">
      <div className="container-narrow legal-container">
        <div className="subpage-header legal-header">
          <span className="subpage-eyebrow">{isPrivacy ? 'Privacy' : 'Terms'}</span>
          <h1 className="h1-display">{isPrivacy ? 'Privacy policy' : 'Terms of use'}</h1>
          <p className="changelog-date">Last updated: 3 December 2026</p>
        </div>

        {isPrivacy ? (
          <div className="legal-sections">
            <section>
              <h4>1. Local-only by design</h4>
              <p>
                Bread Clip runs entirely on your Windows PC. Recorded clips, audio tracks, sidecar metadata, and settings are stored locally on your machine and are never uploaded to our servers.
              </p>
            </section>
            <section>
              <h4>2. Zero accounts or analytics telemetry</h4>
              <p>
                Bread Clip does not require an account, sign-in, or subscription, and does not send usage analytics or background telemetry from the desktop application.
              </p>
            </section>
            <section>
              <h4>3. Update checks &amp; optional downloads</h4>
              <p>
                When checking for application updates or loading the website changelog, your browser or updater connects directly to GitHub Releases (<code>api.github.com</code> / <code>github.com</code>) to fetch release metadata and verify SHA-256 package checksums.
              </p>
            </section>
            <section>
              <h4>4. Contact</h4>
              <p>
                Questions about privacy can be raised via{' '}
                <a href={GITHUB_ISSUES_PAGE} target="_blank" rel="noreferrer" className="inline-link">
                  GitHub Issues
                </a>
                .
              </p>
            </section>
          </div>
        ) : (
          <div className="legal-sections">
            <section>
              <h4>1. Software licence &amp; preview builds</h4>
              <p>
                Bread Clip is provided as free Windows software. Preview builds are actively developed and distributed as unsigned portable packages via GitHub Releases.
              </p>
            </section>
            <section>
              <h4>2. Your recordings</h4>
              <p>
                You retain full ownership and responsibility for everything you record, edit, or share using Bread Clip. Please respect game studio terms and third-party rights when publishing gameplay clips.
              </p>
            </section>
            <section>
              <h4>3. Warranty disclaimer</h4>
              <p>
                Bread Clip is provided on an “as is” basis without warranties of any kind. Always keep backups of important clips before updating or clearing storage folders.
              </p>
            </section>
          </div>
        )}
      </div>
    </main>
  );
};
