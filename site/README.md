# DevSweep website

A static page: `index.html`, `style.css`, `site.js` and `img/`. No build step, no third-party requests.

Preview it: `python3 -m http.server -d site 8000`, then open http://localhost:8000.

## Putting it online

`.github/workflows/pages.yml` deploys this folder to GitHub Pages when `site/` changes on `main`. Turn Pages on once
(Settings, Pages, Source: GitHub Actions), then run the Website workflow by hand for the first deploy.

## After a release

The download links name exact versions, because `releases/latest` can point to either the Mac or the Windows
release. In `index.html`, replace the old version number everywhere (`0.13.0` for Mac, `0.4.1` for Windows).
Older links keep working until you do.

## If the address changes

Links between files are relative, so the site works under any path. Only the `canonical` and `og:` tags in
`index.html` need a full address. They assume `https://karuneshpalekar.github.io/DevSweep/`.

## What the page says, and where it comes from

It opens with the question people ask ("What's filling up my disk?"), shows how a disk fills up over a year, then
AI IDE worktrees, then follows the app: Clean up, Projects, Health. There are no screenshots. The demos
are HTML, and `site.js` makes them work. Without JavaScript the same content reads as plain lists.

The examples are made up, but what they say has to match the app. If one of these changes, change the page too:

- AI IDE worktrees: `Core/Sources/DevSweepCore/Detectors+ClaudeCode.swift`, `Safety.worktreeProblem` and the
  `agent-worktrees` rule (idle for 14 days, nothing uncommitted or untracked, pushed, not locked).
- Clean up: the rules in `Core/Sources/DevSweepCore/Rules/`.
- Projects: the warnings in `Core/Sources/DevSweepCore/Projects/ProjectModels.swift`.

## Images

`img/` holds only the app icon, the favicons and the link-preview picture.

`video/` holds the explainer video (720×1280, captions burned in) and `poster.jpg`, the frame at 2.1 seconds, shown
before it plays. The video comes from `video/web/` on the `feat/explainer-video` branch, where its source is. It sits beside the opening
text, never starts by itself, and downloads only when someone plays it. On narrow screens
a button opens it in full screen instead.
