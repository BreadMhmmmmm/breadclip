import { ArrowDown, ArrowRight } from 'lucide-react';

const steps = [
  {
    name: 'Play', title: 'Never miss the moment.',
    description: 'Keep playing while Bread Clip maintains a rolling replay buffer in the background.',
    image: '/media/screens/product-home.webp', alt: 'Home replay controls',
    target: '#instant-replay',
  },
  {
    name: 'Clip', title: 'Save what just happened.',
    description: 'Press Alt+S or select Save Clip to keep the previous moments of gameplay.',
    image: '/media/videos/gameplay-1.jpg', alt: 'Gameplay recorded in Bread Clip',
    target: '#instant-replay',
  },
  {
    name: 'Share', title: 'Your moments, ready to share.',
    description: 'Find, watch, trim and export your favourite clips from your local library.',
    image: '/media/screens/product-editor.webp', alt: 'Gameplay and export controls in the Bread Clip editor',
    target: '#library',
  },
];

export function HowItWorks() {
  return (
    <>
      <section className="ecosystem" aria-label="Supported graphics hardware">
        <div className="container ecosystem-inner">
          <p>Built for the games you love.</p>
          <ul aria-label="Graphics hardware families"><li>NVIDIA</li><li>AMD</li><li>Intel</li></ul>
        </div>
      </section>
      <section id="features" className="section-block">
        <div className="container">
          <div className="section-header centered-heading">
            <p className="section-label">How it works</p>
            <h2 className="h2-section">From gameplay to great clips.<br /><span>In three simple steps.</span></h2>
          </div>
          <div className="how-grid">
            {steps.map((step) => (
              <article className="how-card" key={step.name}>
                <a href={step.target} className="how-media" aria-label={step.title}>
                  <img src={step.image} alt={step.alt} loading="lazy" />
                  <span>{step.name} <ArrowDown size={14} /></span>
                </a>
                <h3 className="h4-card">{step.title}</h3>
                <p>{step.description}</p>
              </article>
            ))}
          </div>
        </div>
      </section>
    </>
  );
}

const workflow = [
  ['Play your game', '/media/videos/gameplay-2.jpg', '#features'],
  ['Capture your moment', '/media/screens/product-home.webp', '#instant-replay'],
  ['Find your saved clip', '/media/screens/product-clips.webp', '#library'],
  ['Share it', '/media/screens/product-editor.webp', '#library'],
];

export function Workflow() {
  return (
    <section className="section-block workflow-band">
      <div className="container">
        <h2 className="h2-section">From the game to your friends</h2>
        <ol className="workflow-list">
          {workflow.map(([label, src, target]) => (
            <li key={label}>
              <a href={target}>
                <img src={src} alt="" loading="lazy" />
                <span>{label} <ArrowRight size={16} /></span>
              </a>
            </li>
          ))}
        </ol>
      </div>
    </section>
  );
}
