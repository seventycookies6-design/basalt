"""Tier 5: website."""

from __future__ import annotations
import json
import re
import subprocess
from pathlib import Path
import pytest
from config import APP_EXE, DESKTOP_DIR, SERVER_DIR, TEST_BLOCK_APP, WEBSITE_DIR
from ._helpers import NODE_EXE, _FooterLinkParser

# ============ the success page must always offer key recovery actions

# ============ pre-launch intro site: no pricing or checkout while in development

# ================================ honesty and link hygiene (#193)

# =================== the site self-hosts Inter, no third-party font host (B1)

# ==================================================== B3 — site system pass

# ============ the ?server= override must not redirect a customer's email (#285)

class TestSiteServerOverrideIsLocalOnly:
    """
    `Website/checkout.js` used to take the licence server from `?server=` on
    any host, so a shared link such as `support.html?server=https://attacker`
    made the Lost-your-key form post the typed email to that server. The
    override is for tests: it is honoured only on a localhost copy and only
    toward a loopback address. Runs the real script in node with a stub DOM.
    """

    HARNESS = r"""
    const fs = require('fs'), vm = require('vm');
    const [host, search, src] = process.argv.slice(1);
    const sandbox = {
      window: {
        location: { hostname: host, search: search },
        FLOWSHIELD_CONFIG: { licenseServerUrl: 'https://licence.example.test' },
      },
      document: { getElementById: () => null, querySelector: () => null,
                  querySelectorAll: () => [], addEventListener: () => {} },
      URLSearchParams, URL, console, setTimeout, fetch: () => Promise.reject(new Error('x')),
    };
    vm.createContext(sandbox);
    vm.runInContext(fs.readFileSync(src, 'utf8'), sandbox);
    process.stdout.write(sandbox.window.FlowShield.SERVER);
    """

    def _server(self, host: str, search: str) -> str:
        result = subprocess.run(
            [NODE_EXE, "-e", self.HARNESS, host, search,
             str(Path(WEBSITE_DIR) / "checkout.js")],
            capture_output=True, text=True, timeout=30)
        assert result.returncode == 0, result.stderr
        return result.stdout

    def test_production_host_ignores_the_override(self):
        got = self._server("basalt.example", "?server=https://attacker.example")
        assert got == "https://licence.example.test"

    def test_localhost_only_accepts_a_loopback_target(self):
        assert self._server("localhost", "?server=http://localhost:3999") == "http://localhost:3999"
        assert self._server("localhost", "?server=https://attacker.example") \
            == "https://licence.example.test"

    def test_non_urls_are_ignored(self):
        assert self._server("localhost", "?server=javascript:alert(1)") \
            == "https://licence.example.test"

# ============ the redesigned first screen and shield cards (#435)

# ============ the site's depth: the app's language, in CSS (#435)

class TestSiteDepth435:
    """
    DESIGN_SYSTEM.md Part A, Depth, "Site": an opaque base, surfaces at the
    app's two elevations, the same raised buttons with a gradient only on the
    Primary, and translucency only on the navigation bar, at AA over the
    darkest thing that can scroll under it. No decorative gradients, glows,
    grain or texture. Each test fails on the site as #336 left it (the grain
    on body, the hero's column silhouette, no nav-glass or depth tokens).
    """

    ROOT = Path(DESKTOP_DIR).parent
    CSS = Path(WEBSITE_DIR) / "styles.css"
    TOKENS = ROOT / "design" / "tokens.json"

    def _css(self) -> str:
        return re.sub(r"/\*.*?\*/", "", self.CSS.read_text(encoding="utf-8"), flags=re.S)

    def _rules(self) -> list[tuple[str, str]]:
        css = re.sub(r"@media[^{]*\{", "", self._css())
        return [(sel.strip(), body) for sel, body in re.findall(r"([^{}]+)\{([^{}]*)\}", css)]

    def _data(self) -> dict:
        return json.loads(self.TOKENS.read_text(encoding="utf-8"))

    def test_the_site_depth_tokens_reach_the_css_whoever_merges_first(self):
        """
        The app's depth tokens (#430) sit in css_skip until the site uses them.
        css_site keeps the site's set in the CSS whether or not those tokens
        are also app resources skipped from the CSS, so this branch and #430
        regenerate the same styles.css in either merge order.
        """
        import importlib.util
        spec = importlib.util.spec_from_file_location("build_tokens", self.ROOT / "tools" / "build_tokens.py")
        build = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(build)

        data = self._data()
        css = self.CSS.read_bytes().decode("utf-8").replace("\r\n", "\n")
        for token in data["css_site"]:
            assert f"--color-{token}:" in css, f"{token} is in css_site but not in styles.css"
        merged = json.loads(json.dumps(data))
        for token in data["css_site"]:
            if token != "nav-glass":
                merged["app_names"].setdefault(token, token.title().replace("-", ""))
                merged["css_skip"].append(token)
        assert build.css(merged, css) == build.css(data, css)
