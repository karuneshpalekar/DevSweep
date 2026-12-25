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

## The story and the demo

The page has no screenshots. It opens with a story: the screen is a disk, each beat adds a layer, and the words
keep to the free space that's left. `site.js` moves the story along as you scroll. Without JavaScript, or in a very
short window, the same beats read top to bottom.

The demo after it uses the same five layers, and the disk at the end of the page keeps what the visitor left. The
five items live once, in the `.plain` list in `index.html`, and `site.js` builds the demo from it. Without
JavaScript, visitors get that list. The story is an example, not a real person's disk.

Names, labels and explanations come from the rules in `Core/Sources/DevSweepCore/Rules/`
(`xcode-derived-data`, `npm-cache`, `android-system-images`, `kotlin-native-old`, `orphaned-app-data`).
If those rules change, change the page too. Sizes are made-up examples and are marked as such.

## The Pro sign-up

The form is not connected yet: it sends nothing and says so. Before hosting the page, either set `data-endpoint` on
the form in `index.html` to a mailing list's form address (it gets `email` and `wish`, and must allow requests from
this site), or remove the section. Add a privacy note naming that service, and make sure its emails can unsubscribe.

## Images

`img/` holds only the app icon, the favicons and the link-preview picture.
