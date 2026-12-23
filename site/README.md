# DevSweep website

A static page: `index.html`, `style.css`, `site.js` and `img/`. No build step, no third-party requests.

Preview it: `python3 -m http.server -d site 8000`, then open http://localhost:8000.

## After a release

The download links name exact versions, because `releases/latest` can point to either the Mac or the Windows
release. In `index.html`, replace the old version number everywhere (`0.12.1` for Mac, `0.4.0` for Windows).
Older links keep working until you do.

## If the address changes

Links between files are relative, so the site works under any path. Only the `canonical` and `og:` tags in
`index.html` need a full address. They assume `https://karuneshpalekar.github.io/DevSweep/`.

## Images

`img/` holds web-sized copies, cropped from `docs/screenshots/` and the `windows-screenshots` branch. The Mac
History screenshot isn't used because it shows real repository names.
