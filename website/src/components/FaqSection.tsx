import React, { useState } from 'react';
import { Plus, X } from 'lucide-react';
import { FAQ_ITEMS } from '../data/breadClipData';
import './FaqSection.css';

export const FaqSection: React.FC = () => {
  const [openIndex, setOpenIndex] = useState<number | null>(0);

  return (
    <section id="faq" className="section-block faq-section">
      <div className="container faq-layout">
        <div className="section-header">
          <h2 className="h2-section">Frequently asked questions</h2>
        </div>

        <div className="faq-stack">
          {FAQ_ITEMS.map((item, idx) => {
            const isOpen = openIndex === idx;
            return (
              <div key={item.question} className={`faq-item ${isOpen ? 'is-open' : ''}`}>
                <button
                  type="button"
                  className="faq-trigger"
                  aria-expanded={isOpen}
                  onClick={() => setOpenIndex(isOpen ? null : idx)}
                >
                  <span className="faq-q">{item.question}</span>
                  <span className="faq-icon-btn" aria-hidden="true">
                    {isOpen ? <X size={14} /> : <Plus size={14} />}
                  </span>
                </button>
                {isOpen && (
                  <div className="faq-answer">
                    <p>{item.answer}</p>
                  </div>
                )}
              </div>
            );
          })}
        </div>
      </div>
    </section>
  );
};
