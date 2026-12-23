// Everything here is optional: without it the page shows both sets of steps and plain links.
(() => {
  const root = document.documentElement;
  const ua = navigator.userAgent;
  const phone = /iPhone|iPad|iPod|Android/i.test(ua) || (/Macintosh/.test(ua) && navigator.maxTouchPoints > 1);
  const windows = /Windows/i.test(ua);
  root.classList.add('js');

  // Lead with the button for the visitor's computer.
  if (windows) {
    root.classList.add('os-windows');
    for (const cta of document.querySelectorAll('.cta')) {
      cta.querySelector('[data-dl="mac"]').classList.add('quiet');
      cta.querySelector('[data-dl="windows"]').classList.remove('quiet');
      cta.prepend(cta.querySelector('[data-dl="windows"]')); // keep tab order the same as what's seen
    }
  }
  if (phone) document.querySelector('.phone-note').hidden = false;

  // Install tabs.
  const tabs = [...document.querySelectorAll('[role="tab"]')];
  const panel = tab => document.getElementById(tab.getAttribute('aria-controls'));
  const select = name => {
    for (const tab of tabs) {
      const on = tab.id === 'tab-' + name;
      tab.setAttribute('aria-selected', on);
      tab.tabIndex = on ? 0 : -1;
      panel(tab).hidden = !on;
    }
  };
  document.querySelector('.tabs').hidden = false;
  for (const tab of tabs) {
    panel(tab).setAttribute('role', 'tabpanel');
    panel(tab).setAttribute('aria-labelledby', tab.id);
    tab.addEventListener('click', () => select(tab.id.slice(4)));
    tab.addEventListener('keydown', e => {
      if (!['ArrowLeft', 'ArrowRight', 'Home', 'End'].includes(e.key)) return;
      e.preventDefault();
      const i = tabs.indexOf(tab);
      const to = e.key === 'Home' ? 0 : e.key === 'End' ? tabs.length - 1 : (i + 1) % tabs.length;
      select(tabs[to].id.slice(4));
      tabs[to].focus();
    });
  }
  const fromHash = () => {
    const m = location.hash.match(/^#install-(mac|windows)$/);
    if (m) { select(m[1]); document.getElementById('install').scrollIntoView(); }
    return m;
  };
  if (!fromHash()) select(windows ? 'windows' : 'mac');
  addEventListener('hashchange', fromHash);

  // After a download starts, show how to open it, warnings included.
  const status = document.getElementById('status');
  for (const link of document.querySelectorAll('[data-dl]')) {
    link.addEventListener('click', () => {
      const mac = link.dataset.dl === 'mac';
      setTimeout(() => {
        select(link.dataset.dl);
        status.textContent = mac
          ? 'Your download should be starting. macOS will stop DevSweep the first time you open it. Here’s how to allow it.'
          : 'Your download should be starting. Windows may warn you when you run it. Here’s what to click.';
        // They chose the download, so its steps come before Homebrew's.
        if (mac) document.querySelector('#install-mac .platform').after(document.getElementById('mac-download'));
        const title = document.getElementById('install-title');
        title.focus({ preventScroll: true });
        document.getElementById('install').scrollIntoView();
      }, 400);
    });
  }

  // Copy buttons.
  const copy = async (button, text, target) => {
    const label = button.dataset.label ||= button.textContent;
    try {
      await navigator.clipboard.writeText(text);
      button.textContent = 'Copied';
    } catch {
      if (target) getSelection().selectAllChildren(target);
      button.textContent = target ? 'Selected' : 'Couldn’t copy';
    }
    clearTimeout(button.timer);
    button.timer = setTimeout(() => { button.textContent = label; }, 2000);
  };
  for (const b of document.querySelectorAll('[data-copy]')) {
    const code = b.parentElement.querySelector('code');
    b.setAttribute('aria-live', 'polite');
    b.addEventListener('click', () => copy(b, code.textContent, code));
  }
  const page = document.querySelector('[data-copy-page]');
  page.addEventListener('click', () => copy(page, location.href.split('#')[0]));
})();
