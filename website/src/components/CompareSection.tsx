import React from 'react';
import { Check, Minus } from 'lucide-react';
import {
  COMPETITORS,
  FEATURE_COMPARISON_ROWS,
} from '../data/breadClipData';
import './CompareSection.css';

export const CompareSection: React.FC = () => {
  const rows = FEATURE_COMPARISON_ROWS;

  return (
    <section id="compare" className="section-block">
      <div className="container">
        <div className="section-header">
          <p className="section-label">Why Bread Clip?</p>
          <h2 className="h2-section">Everything you need.<br /><span>Nothing you don’t.</span></h2>
          <p className="lead-copy">
            Compare recording features. Scroll the table to see every app.
          </p>
        </div>

        <div className="compare-card">
          <div className="compare-scroll-wrap" tabIndex={0} role="region" aria-label="Comparison table">
            <table className="compare-table">
              <thead>
                <tr>
                  <th className="compare-sticky-col">Category</th>
                  {COMPETITORS.map((comp) => (
                    <th
                      key={comp.id}
                      className={comp.highlighted ? 'is-bread-col' : ''}
                    >
                      <span>{comp.name}</span>
                    </th>
                  ))}
                </tr>
              </thead>
              <tbody>
                {rows.map((row) => (
                  <tr key={row.category}>
                    <td className="compare-sticky-col compare-cat-cell">{row.category}</td>
                    {COMPETITORS.map((comp) => {
                      const cell = row.values[comp.id];
                      return (
                        <td
                          key={comp.id}
                          className={comp.highlighted ? 'is-bread-col' : ''}
                        >
                          <span className="compare-cell-inner">
                            {cell.type === 'yes' && (
                              <Check size={14} className="cell-icon-yes" aria-hidden="true" />
                            )}
                            {cell.type === 'no' && (
                              <Minus size={14} className="cell-icon-no" aria-hidden="true" />
                            )}
                            <span>{cell.label}</span>
                          </span>
                        </td>
                      );
                    })}
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          <p className="compare-footnote">
            Product information: <a href="https://medal.tv/">Medal</a> · <a href="https://steelseries.com/gg/moments">SteelSeries</a> · <a href="https://www.overwolf.com/app/overwolf-outplayed">Outplayed</a> · <a href="https://www.nvidia.com/en-us/geforce/geforce-experience/shadowplay/">NVIDIA</a> · <a href="https://obsproject.com/kb/standard-recording-output-guide">OBS Studio</a>
          </p>
        </div>
      </div>
    </section>
  );
};
