# Site maintenance

The project homepage is a static site in `docs/`. It needs no package installation or build step.

| File | Purpose |
| --- | --- |
| `index.html` | Page content and navigation |
| `styles.css` | Layout and responsive styles |
| `site.js` | Page interactions |
| `assets/` | Four figure SVGs and the favicon |
| `.nojekyll` | Serves the static files without Jekyll processing |

## Preview

Open `docs/index.html` in a browser, or run this command from the repository root:

```sh
python -m http.server 8000 --directory docs
```

Then visit `http://localhost:8000/`. Check both desktop and narrow-screen layouts.

## Content and links

Use relative paths for site resources, such as `./styles.css` and `./assets/lt-adr-system.svg`. Keep these resources inside `docs/` so the site also works under a GitHub Pages project URL.

Link documentation, pseudocode and source files through their full GitHub repository URLs. The existing Markdown documents remain available on GitHub and need no site rendering.

When a figure in the repository's `assets/figures/` changes, update its matching copy in `docs/assets/`. Keep page figures, captions and alternative text consistent. Paper results follow the [README](../README.md); example values follow the outputs and checks in [examples/validation](../examples/validation/). Update related text and diagrams together.

## GitHub Pages

Publishing is configured separately from local preview. These steps do not enable publishing by themselves; deployment status appears in the repository's **Settings → Pages**.

1. Commit and push the site files to `main`.
2. Open **Settings → Pages → Build and deployment**.
3. Select **Deploy from a branch**, choose `main` and `/docs`, then save.
4. Keep `.nojekyll` at the root of `docs/`.
5. After deployment finishes, open **Visit site** and check navigation, figures and mobile layout.

See GitHub's [publishing-source instructions](https://docs.github.com/en/pages/getting-started-with-github-pages/configuring-a-publishing-source-for-your-github-pages-site) and [static-site entry and Jekyll rules](https://docs.github.com/en/pages/getting-started-with-github-pages/creating-a-github-pages-site).
