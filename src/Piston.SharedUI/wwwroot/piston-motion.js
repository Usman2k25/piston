// Piston micro-interactions that need the pointer position. Loaded once by the Web and Mobile hosts.
(() => {
  const finePointer = window.matchMedia('(pointer: fine)').matches;

  // ---- Magnetic buttons: anything with data-magnetic leans towards the cursor; its label leans further. ----
  const RADIUS = 90;
  let active = null;

  const reset = (el) => {
    el.style.transform = '';
    const label = el.querySelector('.mud-button-label');
    if (label) label.style.transform = '';
    el.classList.remove('is-magnet');
  };

  if (finePointer) {
    document.addEventListener('pointermove', (e) => {
      let nearest = null;
      for (const el of document.querySelectorAll('[data-magnetic]')) {
        if (el.disabled) continue;
        const r = el.getBoundingClientRect();
        const cx = r.left + r.width / 2;
        const cy = r.top + r.height / 2;
        const dx = e.clientX - cx;
        const dy = e.clientY - cy;
        // distance from the button's edge, not its centre, so wide buttons feel right
        const ex = Math.max(Math.abs(dx) - r.width / 2, 0);
        const ey = Math.max(Math.abs(dy) - r.height / 2, 0);
        if (Math.hypot(ex, ey) < RADIUS) {
          nearest = el;
          const pull = 1 - Math.hypot(ex, ey) / RADIUS;
          const mx = (dx / (r.width / 2)) * 6 * pull;
          const my = (dy / (r.height / 2)) * 4 * pull;
          el.classList.add('is-magnet');
          el.style.transform = `translate(${mx}px, ${my}px)`;
          const label = el.querySelector('.mud-button-label');
          if (label) label.style.transform = `translate(${mx * 0.6}px, ${my * 0.6}px)`;
          break;
        }
      }
      if (active && active !== nearest) reset(active);
      active = nearest;
    }, { passive: true });
  }

  // ---- Origin-aware menus: a popover grows out of the point you clicked, not from nowhere. ----
  let lastDown = { x: 0, y: 0, t: 0 };
  document.addEventListener('pointerdown', (e) => {
    lastDown = { x: e.clientX, y: e.clientY, t: performance.now() };
  }, { capture: true, passive: true });

  // offset* sizes ignore the running scale animation, unlike getBoundingClientRect.
  const aim = (pop) => {
    const ox = Math.min(Math.max(lastDown.x - pop.offsetLeft, 0), pop.offsetWidth);
    const oy = Math.min(Math.max(lastDown.y - pop.offsetTop, 0), pop.offsetHeight);
    pop.style.transformOrigin = `${ox}px ${oy}px`;
  };

  const opened = new WeakMap(); // popover -> time it opened

  const grow = (pop) => {
    if (performance.now() - lastDown.t > 600) return; // opened by code or keyboard: leave it alone
    opened.set(pop, performance.now());
    aim(pop);
    pop.classList.remove('piston-grow');
    void pop.offsetWidth; // restart the animation
    pop.classList.add('piston-grow');
  };

  new MutationObserver((records) => {
    for (const m of records) {
      const el = m.target;
      if (!el.classList || !el.classList.contains('mud-popover')) continue;
      if (m.attributeName === 'class' && el.classList.contains('mud-popover-open')
          && !(m.oldValue || '').includes('mud-popover-open')) {
        grow(el);
      } else if (m.attributeName === 'style' && performance.now() - (opened.get(el) || 0) < 400) {
        // MudBlazor moved it into place after opening: grow from the click point again.
        // (Re-setting the same origin makes no new mutation, and this stops after 400 ms.)
        aim(el);
      }
    }
  }).observe(document.body, { subtree: true, attributes: true, attributeFilter: ['class', 'style'], attributeOldValue: true });
})();
