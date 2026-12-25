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

  // Tabs, for Health and for the install steps. Without this script every panel shows.
  const tabset = list => {
    const tabs = [...list.querySelectorAll('[role="tab"]')];
    const panel = tab => document.getElementById(tab.getAttribute('aria-controls'));
    const show = id => tabs.forEach(tab => {
      const on = tab.id === id;
      tab.setAttribute('aria-selected', on);
      tab.tabIndex = on ? 0 : -1;
      panel(tab).hidden = !on;
    });
    tabs.forEach((tab, i) => {
      panel(tab).setAttribute('role', 'tabpanel');
      panel(tab).setAttribute('aria-labelledby', tab.id);
      tab.addEventListener('click', () => show(tab.id));
      tab.addEventListener('keydown', e => {
        const to = { ArrowRight: (i + 1) % tabs.length, ArrowLeft: (i + tabs.length - 1) % tabs.length, Home: 0, End: tabs.length - 1 }[e.key];
        if (to === undefined) return;
        e.preventDefault();
        show(tabs[to].id);
        tabs[to].focus();
      });
    });
    list.hidden = false;
    show(tabs[0].id);
    return show;
  };
  tabset(document.querySelector('#health .tabs'));
  const install = tabset(document.querySelector('#install .tabs'));
  const select = os => install('tab-' + os);
  const fromHash = () => {
    const m = location.hash.match(/^#install-(mac|windows)$/);
    if (m) { select(m[1]); document.getElementById('install').scrollIntoView(); }
    return m;
  };
  if (!fromHash()) select(windows ? 'windows' : 'mac');
  addEventListener('hashchange', fromHash);

  // The year: a short scene the visitor controls. It plays once when it comes into view.
  {
    const tape = document.querySelector('.tape');
    const beats = [...tape.querySelectorAll('.beat')];
    const play = tape.querySelector('.play'), back = tape.querySelector('.back'), next = tape.querySelector('.next');
    const last = beats.length - 1;
    let at = 0, timer = 0;
    const ticks = beats.map((b, i) => {
      const t = document.createElement('button');
      t.type = 'button';
      t.setAttribute('aria-label', b.dataset.label);
      t.innerHTML = '<span></span>';
      t.firstChild.textContent = b.dataset.label;
      t.addEventListener('click', () => { stop(); show(i); });
      return t;
    });
    tape.querySelector('.ticks').append(...ticks);
    const show = i => {
      at = i;
      beats.forEach((b, n) => {
        b.classList.toggle('now', n === i);
        for (const s of b.querySelectorAll('.stratum')) s.classList.toggle('down', n <= i);
      });
      tape.classList.toggle('lost', i === last - 1);
      tape.classList.toggle('told', i === last);
      ticks.forEach((t, n) => {
        t.classList.toggle('past', n < i);
        if (n === i) t.setAttribute('aria-current', 'step'); else t.removeAttribute('aria-current');
      });
      back.disabled = i === 0;
      next.disabled = i === last;
      play.textContent = timer ? 'Pause' : i === last ? 'Replay' : 'Play';
    };
    const stop = () => { clearTimeout(timer); timer = 0; tape.querySelector('.beats').setAttribute('aria-live', 'polite'); };
    const start = () => {
      stop();
      tape.querySelector('.beats').setAttribute('aria-live', 'off');
      // Quick while it fills, then a longer hold on the full disk, which has more to read.
      const step = () => {
        if (at + 1 === last) stop(); else wait(at + 1);
        show(at + 1);
      };
      const wait = i => { timer = setTimeout(step, i === last - 1 ? 1800 : 900); };
      const from = at === last ? 0 : at;
      wait(from);
      show(from);
    };
    play.addEventListener('click', () => { if (timer) { stop(); show(at); } else start(); });
    back.addEventListener('click', () => { stop(); show(at - 1); if (back.disabled) next.focus(); });
    next.addEventListener('click', () => { stop(); show(at + 1); if (next.disabled) play.focus(); });
    tape.classList.add('run');
    tape.querySelector('.deck').hidden = false;
    stop();
    show(0);
    if (!matchMedia('(prefers-reduced-motion: reduce)').matches) {
      const seen = new IntersectionObserver(([e]) => { if (e.isIntersecting) { seen.disconnect(); start(); } }, { threshold: .6 });
      seen.observe(tape.querySelector('.beats'));
      tape.addEventListener('click', () => seen.disconnect(), { once: true });
    }
  }

  const gb = n => `${+n.toFixed(1)} GB`;
  const sum = list => list.reduce((n, it) => n + it.size, 0);

  // Clean-up demo: tick, clean, restore, all in one place.
  {
    const box = document.querySelector('.result');
    const $ = s => box.querySelector(s);
    const picks = [...document.querySelectorAll('.pick')].map(el => {
      const seg = document.createElement('div');
      seg.className = 'seg ' + el.dataset.c;
      return { el, seg, to: el.dataset.to, size: +el.dataset.size, input: el.querySelector('input'), undo: el.querySelector('.restore'), gone: false };
    });
    const start = picks.map(it => it.input.checked);
    const FREE = 4;
    const rest = document.createElement('div'), free = document.createElement('div');
    rest.className = 'seg rest';
    free.className = 'seg free';
    rest.style.setProperty('--g', 14);
    $('.disk').append(rest, ...picks.map(it => it.seg), free);
    let cleaned = false;

    const draw = () => {
      const chosen = picks.filter(it => cleaned ? it.gone : it.input.checked);
      const del = chosen.filter(it => it.to === 'delete'), trash = chosen.filter(it => it.to === 'trash');
      $('h3').textContent = cleaned ? `You freed ${gb(sum(del))}` : 'Before you clean';
      $('dt').textContent = cleaned ? 'Deleted' : 'Deleted right away';
      box.querySelectorAll('dt')[1].textContent = cleaned ? 'In the Trash' : 'Goes to the Trash';
      $('.r-delete').textContent = gb(sum(del));
      $('.r-trash').textContent = gb(sum(trash));
      $('.r-note').textContent = !cleaned ? 'Caches rebuild themselves, so they can’t be restored. Anything in the Trash can.'
        : trash.length ? 'Changed your mind? Restore anything that’s in the Trash. The rest of the space comes back when you empty it.'
        : 'Your tools rebuild the caches when they need them.';
      const go = $('.r-go');
      go.textContent = cleaned ? 'Start again' : chosen.length ? `Clean ${chosen.length} item${chosen.length > 1 ? 's' : ''}` : 'Tick something to clean';
      go.disabled = !cleaned && !chosen.length;
      go.classList.toggle('quiet', cleaned);
      for (const it of picks) {
        const deleted = cleaned && it.gone && it.to === 'delete', trashed = cleaned && it.gone && it.to === 'trash';
        it.input.disabled = cleaned;
        it.undo.hidden = !trashed;
        it.el.classList.toggle('done', deleted || trashed);
        it.seg.style.setProperty('--g', deleted ? 0 : it.size);
        it.seg.classList.toggle('gone', deleted);
        it.seg.classList.toggle('trashed', trashed);
        it.seg.classList.toggle('keep', !cleaned && !it.input.checked);
      }
      free.style.setProperty('--g', FREE + (cleaned ? sum(del) : 0));
    };
    for (const it of picks) {
      it.input.addEventListener('change', draw);
      it.undo.addEventListener('click', () => { it.gone = it.input.checked = false; draw(); $('h3').focus({ preventScroll: true }); });
    }
    $('.r-go').addEventListener('click', () => {
      cleaned = !cleaned;
      picks.forEach((it, i) => { if (cleaned) it.gone = it.input.checked; else { it.gone = false; it.input.checked = start[i]; } });
      draw();
    });
    draw();
  }

  // Projects demo: backed-up copies can go and come back, the others say what's in the way.
  {
    const repos = [...document.querySelectorAll('.repo')];
    const tally = document.querySelector('.tally');
    const count = () => {
      const here = repos.filter(el => !el.classList.contains('away'));
      tally.firstElementChild.textContent = gb(here.reduce((n, el) => n + +el.dataset.mb, 0) / 1000);
      tally.lastElementChild.textContent = `in ${here.length} projects on this computer`;
    };
    for (const el of repos) {
      const button = el.querySelector('.pill'), state = el.querySelector('.state'), warning = el.querySelector('.warnbox');
      if (warning) button.setAttribute('aria-expanded', false);
      button.addEventListener('click', () => {
        if (warning) {
          warning.hidden = !warning.hidden;
          button.setAttribute('aria-expanded', !warning.hidden);
          button.textContent = warning.hidden ? 'Remove…' : 'Keep it';
          return;
        }
        const away = el.classList.toggle('away');
        state.className = 'state ' + (away ? 'cloud' : 'ok');
        state.textContent = away ? 'Only on GitHub' : 'Up to date';
        button.textContent = away ? 'Download' : 'Remove copy';
        button.setAttribute('aria-label', (away ? 'Download ' : 'Remove the copy of ') + el.dataset.name);
        count();
      });
    }
    tally.setAttribute('role', 'status');
  }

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
        document.getElementById('install').scrollIntoView({ behavior: 'instant' });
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
