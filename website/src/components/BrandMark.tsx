import React, { useEffect, useState } from 'react';

interface BrandMarkProps {
  size?: number;
  color?: string;
  className?: string;
}

/** Official Bread Clip splash-screen logo from Tray/Assets/bread-clip.ico */
export const BrandMark: React.FC<BrandMarkProps> = ({
  size = 24,
  className,
}) => (
  <img
    src="/assets/bread-clip.ico"
    alt="Bread Clip logo"
    width={size}
    height={size}
    className={className}
    style={{ objectFit: 'contain', display: 'block' }}
  />
);

interface BreadMascotProps {
  mood?: 'idle' | 'happy';
  size?: number;
  tooltip?: string;
  className?: string;
}

export const BreadMascot: React.FC<BreadMascotProps> = ({
  mood = 'idle',
  size = 44,
  tooltip = 'Desktop Companion · Opt-in in Settings',
  className = '',
}) => {
  const [hovered, setHovered] = useState(false);
  const [spark, setSpark] = useState(false);

  useEffect(() => {
    if (mood === 'happy') {
      setSpark(true);
      const t = window.setTimeout(() => setSpark(false), 1800);
      return () => window.clearTimeout(t);
    }
    return undefined;
  }, [mood]);

  return (
    <div
      className={`bread-mascot-wrap ${spark ? 'is-happy' : ''} ${className}`}
      onMouseEnter={() => setHovered(true)}
      onMouseLeave={() => setHovered(false)}
      onFocus={() => setHovered(true)}
      onBlur={() => setHovered(false)}
      tabIndex={0}
      role="img"
      aria-label={`Bread Clip mascot — ${tooltip}`}
      style={{ position: 'relative', display: 'inline-flex', alignItems: 'center', justifyContent: 'center' }}
    >
      <img
        src="/assets/bread-mascot.png"
        alt="Bread Clip pixel bread mascot"
        width={size}
        height={size}
        style={{
          imageRendering: 'pixelated',
          transition: 'transform 0.28s cubic-bezier(0.22, 1, 0.36, 1)',
          transform: spark
            ? 'translateY(-6px) scale(1.08)'
            : hovered
              ? 'translateY(-2px) scale(1.04)'
              : 'translateY(0)',
          filter: 'drop-shadow(0 8px 16px rgba(0,0,0,0.45))',
        }}
      />
      {(hovered || spark) && (
        <span
          style={{
            position: 'absolute',
            bottom: 'calc(100% + 8px)',
            left: '50%',
            transform: 'translateX(-50%)',
            background: '#18191b',
            border: '1px solid rgba(255,255,255,0.12)',
            color: '#f3f3f2',
            fontSize: '11.5px',
            lineHeight: 1.3,
            padding: '5px 10px',
            borderRadius: '999px',
            whiteSpace: 'nowrap',
            boxShadow: '0 8px 20px rgba(0,0,0,0.5)',
            pointerEvents: 'none',
            zIndex: 10,
          }}
        >
          {spark ? 'Clip saved!' : tooltip}
        </span>
      )}
    </div>
  );
};
