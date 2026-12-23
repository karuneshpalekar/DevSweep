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

## The demo

The page has no screenshots. The disk and the demo are HTML and CSS. The five demo items live once, in the
`.plain` list in `index.html`, and `site.js` builds the demo from it. Without JavaScript, visitors get that list.

Names, labels and explanations come from the rules in `Core/Sources/DevSweepCore/Rules/`
(`xcode-derived-data`, `npm-cache`, `android-system-images`, `kotlin-native-old`, `orphaned-app-data`).
If those rules change, change the page too. Sizes are made-up examples and are marked as such.

## Images

`img/` holds only the app icon, the favicons and the link-preview picture.
