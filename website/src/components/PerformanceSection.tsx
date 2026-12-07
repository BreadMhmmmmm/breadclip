import React from 'react';
import { VERIFIED_METRICS } from '../data/breadClipData';
import './PerformanceSection.css';

export const PerformanceSection: React.FC = () => (
  <section id="performance" className="section-block">
    <div className="container performance-layout">
      <div className="section-header">
        <p className="section-label">Built for performance</p>
        <h2 className="h2-section">More game.<br /><span>Less overhead.</span></h2>
        <p className="lead-copy">Gaming Mode pauses thumbnail, chart and animation work while a game is focused. Cross-game CapFrameX benchmarks are pending.</p>
        <img className="showcase-image performance-image" src="/media/screens/settings-dark.png" width={1920} height={1040} loading="lazy" alt="Bread Clip settings in dark mode" />
      </div>

      <div>
        <figure className="gaming-chart">
          <figcaption>Gaming Mode · CPU use</figcaption>
          <div className="gaming-chart-row"><span>Off</span><meter min={0} max={25} value={20.6}>20.6%</meter><strong>18.7–20.6%</strong></div>
          <div className="gaming-chart-row"><span>On</span><meter min={0} max={25} value={9}>9.0%</meter><strong>6.6–9.0%</strong></div>
          <p>Percentage of one logical core. Bars show the high end of each measured range.</p>
          <p>Windows 11 · RTX 4070 Ti · 2560×1440 at 30 FPS · Balanced, direct NVENC. Two roughly four-second desktop samples per mode with game, mic and Discord audio enabled.</p>
        </figure>
        <dl className="performance-ledger">
          {VERIFIED_METRICS.map((metric) => (
            <div className="performance-row" key={metric.id}>
              <dt>{metric.label}</dt>
              <dd>
                <strong className={metric.verified ? 'performance-value' : 'performance-pending'}>
                  {metric.verified ? metric.value : 'Pending CapFrameX'}
                </strong>
                <p>{metric.detail}</p>
                <small>{metric.condition}</small>
              </dd>
            </div>
          ))}
        </dl>
        <p className="performance-note">
          Capture queues up to 3 GPU frames, uses no software encoding fallback in the capture path,
          and limits NVENC to 2 sessions per monitor.
        </p>
      </div>
    </div>
  </section>
);
