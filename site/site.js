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

  // The story. Scrolling through it is a year passing, so position picks the beat.
  const story = document.querySelector('.story');
  const beats = [...story.querySelectorAll('.beat')];
  let beat = -1;
  const tell = () => {
    if (!story.classList.contains('live')) return;
    const at = -(story.getBoundingClientRect().top - 61) / (innerHeight * .72);
    const now = Math.max(0, Math.min(beats.length - 1, Math.round(at)));
    if (now === beat) return;
    beat = now;
    beats.forEach((b, i) => {
      b.classList.toggle('now', i === now);
      b.querySelector('.layer')?.classList.toggle('down', i <= now);
    });
    beats[0].querySelector('.tale').inert = now > 0;
    story.dataset.mode = beats[now].classList.contains('lost') ? 'lost' : beats[now].classList.contains('named') ? 'named' : 'memory';
  };
  // A very short window has no room for the scene, so it keeps the plain version.
  const stageStory = () => {
    const live = innerHeight >= 600;
    if (live !== story.classList.contains('live')) {
      story.classList.toggle('live', live);
      beats[0].querySelector('.tale').inert = false;
      beat = -1;
    }
    tell();
  };
  stageStory();
  addEventListener('scroll', tell, { passive: true });
  addEventListener('resize', stageStory);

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

  // The demo. Its items are read from the plain list in the page, so the words live in one place.
  const stage = document.querySelector('.stage');
  const make = (tag, cls, text) => {
    const el = document.createElement(tag);
    if (cls) el.className = cls;
    if (text) el.textContent = text;
    return el;
  };
  const gb = n => `${+n.toFixed(1)} GB`;
  const sum = list => list.reduce((n, it) => n + it.size, 0);
  const FREE = 4;
  const STEPS = ['scan', 'understand', 'review', 'restore'];
  const still = matchMedia('(prefers-reduced-motion: reduce)');
  const narrow = matchMedia('(max-width: 800px)');
  let step = 0, opened = null, restored = null;

  const explain = make('div', 'explain');
  explain.id = 'explain';
  const items = [...document.querySelectorAll('.plain .item')].map(el => {
    const it = { ...el.dataset, size: +el.dataset.size, words: el.querySelector('dl'), ticked: el.dataset.id !== 'slack', back: false };
    it.row = make('li', 'row');
    it.row.style.setProperty('--vt', 'row-' + it.id);
    const line = make('div', 'line');
    const label = make('label', 'tick');
    it.box = make('input');
    it.box.type = 'checkbox';
    it.box.id = 'tick-' + it.id;
    it.box.checked = it.ticked;
    it.box.setAttribute('aria-label', 'Clean ' + it.name);
    label.append(it.box);
    it.tick = label;
    it.open = make('button', 'open');
    it.open.type = 'button';
    it.open.setAttribute('aria-controls', 'explain');
    const name = make('span', 'name', it.name);
    name.append(make('small', '', it.risk));
    it.open.append(make('span', 'swatch ' + it.id), name);
    it.undo = make('button', 'restore', 'Restore');
    it.undo.type = 'button';
    it.undo.setAttribute('aria-label', 'Restore ' + it.name);
    line.append(label, it.open, make('span', 'size', gb(it.size)), it.undo);
    it.row.append(line);
    it.seg = make('div', 'seg ' + it.id);

    it.box.addEventListener('change', () => { it.ticked = it.box.checked; draw(); });
    it.open.addEventListener('click', () => {
      if (step === 0) return go(1, it);
      opened = opened === it && step !== 1 ? null : it;
      draw();
    });
    it.undo.addEventListener('click', () => {
      it.back = true;
      restored = it;
      move(() => { draw(); stage.querySelector('.say h3').focus({ preventScroll: true }); });
    });
    return it;
  });

  const desk = stage.querySelector('.desk');
  const group = (cls, title, note) => {
    const el = make('section', 'group ' + cls);
    const list = make('ul');
    const total = make('span');
    if (title) {
      const h = make('h4', '', title);
      h.append(total);
      el.append(h, make('p', '', note));
    }
    el.append(list);
    desk.append(el);
    return { el, list, total };
  };
  const groups = {
    all: group('all'),
    delete: group('', 'Deleted right away', 'These rebuild on their own, so there’s nothing to restore.'),
    trash: group('', 'Goes to the Trash', 'Restore these from History until you empty the Trash.'),
    kept: group('', 'Still on your disk', 'Exactly where it was.'),
  };
  const rest = make('div', 'seg rest'), free = make('div', 'seg free');
  rest.style.setProperty('--g', 14);
  stage.querySelector('.meter .disk').append(rest, ...items.map(it => it.seg), free);
  const buttons = [...stage.querySelectorAll('.steps button')];
  const next = stage.querySelector('.next');
  const made = document.querySelector('.made'), remains = document.querySelector('.remains');

  const place = it => step < 2 ? 'all' : step === 2 ? it.to : !it.ticked || it.back ? 'kept' : it.to;

  function draw() {
    const chosen = items.filter(it => it.ticked);
    const cleaned = step === 3;
    const deleted = cleaned ? chosen.filter(it => it.to === 'delete') : [];
    const trashed = cleaned ? chosen.filter(it => it.to === 'trash' && !it.back) : [];
    desk.className = 'desk at-' + STEPS[step];

    const said = [
      ['See what’s taking the space.', 'A scan only reads. It changes nothing on your disk.'],
      ['Every item explains itself.', 'Choose one to see what it is, why it’s here and what happens if it goes.'],
      ['Nothing happens until you say so.', 'Tick what should go. DevSweep sorts it by what will really happen.'],
      restored ? ['It’s back.', `${restored.name} is where it was before.`]
        : trashed.length ? ['Changed your mind? Put it back.', 'Anything in the Trash can return. Caches can’t, but your tools rebuild them.']
        : ['Done.', 'Your tools rebuild these caches when they need them, so there’s nothing to restore.'],
    ][step];
    const [title, text] = stage.querySelector('.say').children;
    if (title.textContent !== said[0]) title.textContent = said[0];
    if (text.textContent !== said[1]) text.textContent = said[1];

    buttons.forEach((b, i) => {
      b.parentElement.classList.toggle('done', i < step);
      if (i === step) b.setAttribute('aria-current', 'step'); else b.removeAttribute('aria-current');
    });
    buttons[3].disabled = !chosen.length;
    next.textContent = ['Open an item', 'Review before cleaning', chosen.length ? `Clean ${chosen.length} item${chosen.length > 1 ? 's' : ''}` : 'Tick an item to clean', 'Start again'][step];
    next.disabled = step === 2 && !chosen.length;
    next.classList.toggle('quiet', step === 3);

    for (const [key, g] of Object.entries(groups)) {
      const mine = items.filter(it => place(it) === key);
      g.el.hidden = !mine.length;
      // Only move rows that changed group: moving a row would drop keyboard focus.
      if (mine.some((it, i) => g.list.children[i] !== it.row) || g.list.children.length !== mine.length) g.list.append(...mine.map(it => it.row));
      g.total.textContent = gb(sum(step === 2 ? mine.filter(it => it.ticked) : mine));
    }
    groups.trash.el.querySelector('h4').firstChild.data = cleaned ? 'In the Trash' : 'Goes to the Trash';

    for (const it of items) {
      const inTrash = trashed.includes(it);
      it.tick.hidden = step !== 2;
      it.undo.hidden = !inTrash;
      it.row.classList.toggle('on', it === opened);
      it.open.setAttribute('aria-expanded', it === opened);
      it.seg.style.setProperty('--g', deleted.includes(it) ? 0 : it.size);
      it.seg.classList.toggle('gone', deleted.includes(it));
      it.seg.classList.toggle('trashed', inTrash);
      it.seg.classList.toggle('dim', (step === 1 && opened && it !== opened) || (step === 2 && !it.ticked));
    }
    free.style.setProperty('--g', FREE + sum(deleted));
    stage.querySelector('.free-now').textContent = gb(FREE + sum(deleted)) + ' free';
    stage.querySelector('.trash-now').textContent = trashed.length ? `${gb(sum(trashed))} more when you empty the Trash` : '';

    // The end of the page keeps what you decided here.
    if (cleaned) {
      made.textContent = `In the demo, you made ${gb(sum(deleted) + sum(trashed))} of room` + (trashed.length ? ', once the Trash is empty.' : '.');
      made.hidden = !deleted.length && !trashed.length;
      remains.replaceChildren(...items.filter(it => !deleted.includes(it) && !trashed.includes(it)).map(it => {
        const el = make('div', 'layer ' + it.id);
        el.append(make('strong', '', it.name));
        return el;
      }), remains.lastElementChild);
    }

    if (opened) {
      explain.replaceChildren(make('h4', '', opened.name), opened.words.cloneNode(true));
      (step === 1 && !narrow.matches ? desk : opened.row).append(explain);
    } else explain.remove();
  }

  // Rows glide to their new group where the browser can do it.
  const move = change => {
    if (document.startViewTransition && !still.matches) document.startViewTransition(change); else change();
  };
  function go(to, item) {
    if (to < 3 || step === 3) { restored = null; for (const it of items) it.back = false; }
    move(() => {
      step = to;
      opened = to === 1 ? item || items[0] : null;
      draw();
      if (stage.getBoundingClientRect().top < 0) stage.scrollIntoView({ behavior: 'instant' });
    });
  }
  buttons.forEach((b, i) => b.addEventListener('click', () => { if (i !== step) go(i); }));
  next.addEventListener('click', () => {
    if (step === 3) for (const it of items) it.box.checked = it.ticked = it.id !== 'slack';
    go((step + 1) % 4);
  });
  narrow.addEventListener('change', draw);
  document.querySelector('.plain').hidden = true;
  stage.hidden = false;
  document.querySelector('#how .lead').textContent = 'It’s the same disk, with the same five layers. Go ahead.';
  draw();

  // Find a tool in the list.
  const find = document.querySelector('.find');
  const said = find.querySelector('p');
  find.hidden = false;
  find.querySelector('input').addEventListener('input', e => {
    const q = e.target.value.trim().toLowerCase();
    let hits = 0;
    for (const area of document.querySelectorAll('.index > div')) {
      const whole = q && area.querySelector('dt').textContent.toLowerCase().includes(q);
      let any = whole;
      for (const li of area.querySelectorAll('li')) {
        const hit = Boolean(q && (whole || li.textContent.toLowerCase().includes(q)));
        li.classList.toggle('hit', hit);
        if (hit) { hits++; any = true; }
      }
      area.classList.toggle('miss', Boolean(q && !any));
    }
    said.textContent = !q ? '' : hits ? `Yes. ${hits} match${hits > 1 ? 'es' : ''} below.` : 'Not on this short list. The full rules on GitHub may have it.';
  });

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

  // Pro sign-up. With no data-endpoint set, nothing is sent and the form says so.
  const signup = document.querySelector('.signup');
  document.getElementById('pro').hidden = false;
  signup.addEventListener('submit', async event => {
    event.preventDefault();
    const said = signup.querySelector('.said'), send = signup.querySelector('button');
    if (!signup.dataset.endpoint) {
      said.textContent = 'This is a preview. Sign-up isn’t connected yet, so nothing was sent.';
      return;
    }
    send.disabled = true;
    said.textContent = 'Sending…';
    try {
      const reply = await fetch(signup.dataset.endpoint, { method: 'POST', body: new FormData(signup) });
      if (!reply.ok) throw new Error(reply.status);
      signup.reset();
      said.textContent = 'You’re on the list.';
    } catch {
      said.textContent = 'That didn’t go through. Please try again.';
    }
    send.disabled = false;
  });
})();
