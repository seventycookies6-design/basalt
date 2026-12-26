"""Tier 5: design tokens."""

from __future__ import annotations
import json
import re
import subprocess
import sys
from pathlib import Path
import pytest
from config import APP_EXE, DESKTOP_DIR, SERVER_DIR, TEST_BLOCK_APP, WEBSITE_DIR

# ============ app and site colours come from one file (DESIGN_SYSTEM.md §14)

class TestDesignTokensStayInSync:
    """
    Colours were typed twice, in Theme.xaml and styles.css, and drifted. They
    now come from design/tokens.json through tools/build_tokens.py; these tests
    fail when someone edits a generated file by hand or forgets to regenerate.
    """

    ROOT = Path(DESKTOP_DIR).parent

    def test_generated_token_files_are_current(self):
        result = subprocess.run(
            [sys.executable, str(self.ROOT / "tools" / "build_tokens.py"), "--check"],
            cwd=str(self.ROOT), capture_output=True, text=True, timeout=60)
        assert result.returncode == 0, result.stdout + result.stderr

    def test_a_token_change_reaches_both_the_app_and_the_site(self, tmp_path):
        import importlib.util
        spec = importlib.util.spec_from_file_location("build_tokens", self.ROOT / "tools" / "build_tokens.py")
        build = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(build)

        data = json.loads((self.ROOT / "design" / "tokens.json").read_text(encoding="utf-8"))
        data["themes"]["dark"]["primary"] = "#123456"
        css = (Path(WEBSITE_DIR) / "styles.css").read_bytes().decode("utf-8").replace("\r\n", "\n")

        assert '<Color x:Key="PrimaryColor">#FF123456</Color>' in build.xaml(data, "dark")
        # A referenced token follows the colour it points at.
        assert '<Color x:Key="PrimarySoftColor">#33123456</Color>' in build.xaml(data, "dark")
        dark_css = build.css(data, css).split('html[data-theme="dark"]')[1]
        assert "--color-primary: #123456;" in dark_css

# ============ the app must fit small screens (roadmap 1.13)

# ===================== every colour is a token, and every token exists (§2)

class TestContrastAndTokensA3:
    """
    UI-SPEC.md A3 (#147, DESIGN_SYSTEM.md §2): text-faint and the light-theme
    ok/warn/danger values were measured below WCAG 2.1's 4.5:1 normal-text
    threshold. This computes the ratios straight from design/tokens.json --
    the single source of truth -- for every pair in DESIGN_SYSTEM.md's
    "Contrast" table, in both themes.

    Proven to fail first: run against the pre-fix values (text-faint dark
    #7E7B73 / light #8A867E; ok light #2F7D4A; warn light #9A6B1F; danger
    light #B33A4A) and text-faint on surface measures 4.07:1 (dark) / 3.27:1
    (light) -- both below 4.5, matching the doc's own "current" column -- and
    the light ok/warn pairs also fail. Restoring the pre-fix hex values below
    and rerunning reproduces that failure; the fixed values in tokens.json
    pass every pair.
    """

    ROOT = Path(DESKTOP_DIR).parent
    TOKENS = ROOT / "design" / "tokens.json"

    PRE_FIX_TEXT_FAINT = {"dark": "#7E7B73", "light": "#8A867E"}
    PRE_FIX_STATUS_LIGHT = {"ok": "#2F7D4A", "warn": "#9A6B1F", "danger": "#B33A4A"}

    # Every pair DESIGN_SYSTEM.md §2's "Contrast" table measures.
    PAIRS = [
        ("text", "bg"),
        ("text-muted", "bg"),
        ("text-faint", "surface"),
        ("primary", "bg"),
        ("primary-ink", "primary"),
        ("warn", "bg"),
        ("ok", "bg"),
        ("danger", "bg"),
    ]

    THRESHOLD = 4.5

    @staticmethod
    def _hex_to_rgb(value: str) -> tuple[int, int, int]:
        value = value.lstrip("#")
        return int(value[0:2], 16), int(value[2:4], 16), int(value[4:6], 16)

    @classmethod
    def _resolve(cls, theme: dict, name: str, seen: tuple = ()) -> tuple[int, int, int, float]:
        """A token as (r, g, b, alpha), following {"ref", "alpha"} references --
        the same resolution rule tools/build_tokens.py uses."""
        assert name not in seen, f"circular token reference: {seen + (name,)}"
        value = theme[name]
        if isinstance(value, str):
            r, g, b = cls._hex_to_rgb(value)
            return r, g, b, 1.0
        r, g, b, _ = cls._resolve(theme, value["ref"], seen + (name,))
        return r, g, b, float(value["alpha"])

    @staticmethod
    def _composite(fg: tuple[int, int, int, float], bg: tuple[int, int, int, float]) -> tuple[int, int, int]:
        """Alpha-composite fg over bg (both already resolved), for tokens defined as a ref+alpha."""
        fr, fg_, fb, fa = fg
        br, bgc, bb, _ba = bg
        return (
            round(fr * fa + br * (1 - fa)),
            round(fg_ * fa + bgc * (1 - fa)),
            round(fb * fa + bb * (1 - fa)),
        )

    @staticmethod
    def _luminance(rgb: tuple[int, int, int]) -> float:
        def lin(c: int) -> float:
            c = c / 255
            return c / 12.92 if c <= 0.03928 else ((c + 0.055) / 1.055) ** 2.4
        r, g, b = rgb
        return 0.2126 * lin(r) + 0.7152 * lin(g) + 0.0722 * lin(b)

    @classmethod
    def _contrast(cls, rgb1: tuple[int, int, int], rgb2: tuple[int, int, int]) -> float:
        l1, l2 = cls._luminance(rgb1), cls._luminance(rgb2)
        lighter, darker = max(l1, l2), min(l1, l2)
        return (lighter + 0.05) / (darker + 0.05)

    def _ratio(self, theme: dict, fg_name: str, bg_name: str) -> float:
        fg = self._resolve(theme, fg_name)
        bg = self._resolve(theme, bg_name)
        fg_rgb = self._composite(fg, bg) if fg[3] < 1.0 else fg[:3]
        bg_rgb = bg[:3]
        return self._contrast(fg_rgb, bg_rgb)

    def _themes(self) -> dict:
        return json.loads(self.TOKENS.read_text(encoding="utf-8"))["themes"]

    @pytest.mark.parametrize("theme_name", ["dark", "light"])
    def test_every_section_2_pair_meets_wcag_normal_text(self, theme_name):
        themes = self._themes()
        theme = themes[theme_name]
        failures = []
        for fg_name, bg_name in self.PAIRS:
            ratio = self._ratio(theme, fg_name, bg_name)
            if ratio < self.THRESHOLD:
                failures.append(f"{fg_name} on {bg_name} ({theme_name}): {ratio:.2f}:1")
        assert not failures, (
            "tokens.json pairs fail WCAG 2.1's 4.5:1 normal-text threshold: "
            + "; ".join(failures)
        )

    @pytest.mark.parametrize("theme_name", ["dark", "light"])
    def test_pre_fix_values_would_have_failed(self, theme_name):
        """Confirms this test is actually load-bearing: swap in the exact
        pre-fix hex values DESIGN_SYSTEM.md's "current" column measured, and
        the same computation must fail below 4.5:1."""
        themes = self._themes()
        theme = dict(themes[theme_name])
        theme["text-faint"] = self.PRE_FIX_TEXT_FAINT[theme_name]
        if theme_name == "light":
            theme.update(self.PRE_FIX_STATUS_LIGHT)

        ratio = self._ratio(theme, "text-faint", "surface")
        assert ratio < self.THRESHOLD, (
            f"expected the pre-fix text-faint/surface ratio to fail below 4.5:1, got {ratio:.2f}:1 "
            f"-- this test would no longer prove the fix does anything")

        if theme_name == "light":
            for status in ("ok", "warn"):
                ratio = self._ratio(theme, status, "bg")
                assert ratio < self.THRESHOLD, (
                    f"expected the pre-fix light {status}/bg ratio to fail below 4.5:1, got {ratio:.2f}:1")

# ================================= the light theme and the keyboard (F21, #236)

# ============================== the Basalt stone look (light marble, dark basalt)

# ================================ the depth system of the redesign (#430)

class TestDepthTokens430:
    """
    DESIGN_SYSTEM.md Part A, Depth, and design/redesign-2026-11/README.md: the
    window's Mica base and its solid fallback, three elevations, highlights,
    hairlines, raised and recessed control materials, and the gradient stops.
    They enter through design/tokens.json like every other colour.

    Text now sits on these surfaces, many of them translucent layers over an
    elevation, so each pair is measured as composited, layer by layer, the
    way it is drawn. Every pair here is in §2's table.
    """

    ROOT = Path(DESKTOP_DIR).parent
    DEPTH = ("mica", "mica-fallback", "elev-1", "elev-2", "elev-3", "acrylic",
             "highlight-1", "highlight-2", "highlight-3", "hairline", "divider",
             "control", "control-hover", "control-pressed", "control-highlight",
             "control-edge", "control-shadow", "well", "well-edge", "well-line",
             "segment-track", "thumb", "primary-grad-top", "primary-grad-bottom",
             "primary-highlight", "primary-edge", "primary-shadow",
             "ring-grad-start", "ring-grad-end", "glow")

    #: (text token, then the layers under it from the top down; the last is opaque)
    PAIRS = [
        ("text", "mica"), ("text-muted", "mica"), ("text-faint", "mica"),
        ("text", "mica-fallback"), ("text-muted", "mica-fallback"), ("text-faint", "mica-fallback"),
        ("text", "elev-1"), ("text-muted", "elev-1"), ("text-faint", "elev-1"),
        ("text", "elev-2"), ("text-muted", "elev-2"), ("text-faint", "elev-2"),
        ("text", "elev-3"), ("text-muted", "elev-3"),
        ("primary", "mica"), ("primary", "elev-1"), ("primary", "elev-2"),
        ("primary-ink", "primary-grad-top"), ("primary-ink", "primary-grad-bottom"),
        ("text", "control", "elev-1"), ("text", "control", "elev-2"),
        ("text", "control-hover", "elev-2"), ("danger", "control", "elev-1"),
        ("text", "well", "elev-2"), ("text-faint", "well", "elev-2"), ("text-faint", "well", "elev-1"),
        ("text-muted", "segment-track", "elev-2"), ("text", "thumb"),
    ]

    def data(self) -> dict:
        return json.loads((self.ROOT / "design" / "tokens.json").read_text(encoding="utf-8"))

    @staticmethod
    def _rgba(theme: dict, name: str) -> tuple[float, float, float, float]:
        value = theme[name]
        if isinstance(value, str):
            v = value.lstrip("#")
            return int(v[0:2], 16), int(v[2:4], 16), int(v[4:6], 16), 1.0
        r, g, b, _ = TestDepthTokens430._rgba(theme, value["ref"])
        return r, g, b, float(value["alpha"])

    @staticmethod
    def _over(top, base):
        a = top[3]
        return tuple(top[i] * a + base[i] * (1 - a) for i in range(3)) + (1.0,)

    def ratio(self, theme: dict, fg: str, *layers: str) -> float:
        under = self._rgba(theme, layers[-1])
        assert under[3] == 1.0, f"{layers[-1]} must be opaque to measure on"
        for layer in reversed(layers[:-1]):
            under = self._over(self._rgba(theme, layer), under)
        top = self._over(self._rgba(theme, fg), under)
        return TestContrastAndTokensA3._contrast(
            tuple(round(c) for c in top[:3]), tuple(round(c) for c in under[:3]))

    def test_every_depth_token_exists_in_both_themes_with_an_app_name(self):
        data = self.data()
        for theme in ("dark", "light"):
            missing = [t for t in self.DEPTH if t not in data["themes"][theme]]
            assert not missing, f"{theme} lacks {missing}"
        assert all(t in data["app_names"] for t in self.DEPTH)

    @pytest.mark.parametrize("theme_name", ["dark", "light"])
    def test_text_on_every_depth_surface_meets_wcag_normal_text(self, theme_name):
        theme = self.data()["themes"][theme_name]
        failures = [f"{' on '.join(pair)}: {self.ratio(theme, *pair):.2f}:1"
                    for pair in self.PAIRS if self.ratio(theme, *pair) < 4.5]
        assert not failures, f"{theme_name}: " + "; ".join(failures)

    @staticmethod
    def _theme_styles() -> str:
        styles_dir = Path(DESKTOP_DIR) / "Styles"
        paths = [styles_dir / "Theme.xaml", *sorted(styles_dir.glob("Controls.*.xaml"))]
        assert len(paths) > 1, "expected split Controls.*.xaml dictionaries"
        return "\n".join(p.read_text(encoding="utf-8-sig") for p in paths)

    def test_faint_text_stays_off_the_flyout(self):
        """text-faint on E3 measures 4.41:1 in dark, under AA, so §2 marks it
        not for text, and nothing drawn on an E3 flyout uses InkFaint."""
        assert self.ratio(self.data()["themes"]["dark"], "text-faint", "elev-3") < 4.5, \
            "if this pair now passes, add it to PAIRS and drop this test"
        theme = self._theme_styles()
        for key in ("Flyout", "Dropdown", "DropdownItem", "DropdownToggle"):
            marker = f'<Style x:Key="{key}" '
            assert marker in theme, f"style {key} missing from Theme/Controls dictionaries"
            style = theme.split(marker, 1)[1].split("</Style>", 1)[0]
            assert "InkFaint" not in style, f"{key} draws faint text on E3"
        pickers = (Path(DESKTOP_DIR) / "Styles" / "Pickers.xaml").read_text(encoding="utf-8-sig")
        calendar = pickers.split('<Style x:Key="PickerCalendar" ', 1)[1].split("</Style>", 1)[0]
        assert "InkFaint" not in calendar

    def test_the_brushes_and_shadows_are_generated_for_both_themes(self):
        """Gradients, elevations and shadows swap with the theme, so they live
        in the Tokens dictionaries, never in Theme.xaml or Controls.*.xaml."""
        brushes = self.data()["app_brushes"]
        theme = self._theme_styles()
        for name in ("Tokens.xaml", "Tokens.Light.xaml"):
            tokens = (Path(DESKTOP_DIR) / "Styles" / name).read_text(encoding="utf-8")
            for key in brushes:
                assert f'x:Key="{key}"' in tokens, f"{name} lacks {key}"
                assert f'x:Key="{key}"' not in theme, f"{key} is defined in Theme/Controls XAML"
            # Shadows fall straight down and are never coloured (Part A, Depth).
            for effect in re.findall(r"<DropShadowEffect [^>]+/>", tokens):
                assert 'Direction="270"' in effect and "{StaticResource ShadowColor}" in effect, effect
        assert "<DropShadowEffect" not in theme, "a shadow in Theme/Controls XAML would not follow the theme"

    def test_gradients_appear_only_where_part_a_allows(self):
        """Part A: gradients only on the ring's arc, the Primary button, a toggle
        that is on, and the sprint glow. Among the shared styles, that is
        BtnPrimary and the two switches."""
        theme = self._theme_styles()
        users = set()
        for block in re.split(r'(?=<Style x:Key=")', theme)[1:]:
            key = re.match(r'<Style x:Key="(\w+)"', block).group(1)
            if re.search(r"\{DynamicResource \w+Gradient\}", block):
                users.add(key)
        assert users == {"BtnPrimary", "Switch", "SwitchStated"}, users
        assert "LinearGradientBrush" not in theme and "RadialGradientBrush" not in theme

    def test_the_mac_app_does_not_get_the_windows_depth_tokens(self):
        """On Apple platforms the system materials replace the depth system."""
        data = self.data()
        assert set(self.DEPTH) <= set(data["apple_skip"])
        xcassets = self.ROOT / "AppleApps" / "Basalt" / "Tokens.xcassets"
        for token in ("mica", "elev-1", "control"):
            assert not (xcassets / f"{data['app_names'][token]}.colorset").exists()
        assert (xcassets / "Primary.colorset").exists()

    def test_a_surface_brush_carries_its_highlight_on_top(self):
        """The top highlight is composited onto the first rows of the surface
        brush, opaque, with the elevation colour below it."""
        import importlib.util
        spec = importlib.util.spec_from_file_location("build_tokens", self.ROOT / "tools" / "build_tokens.py")
        build = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(build)
        data = self.data()
        dark = build.xaml(data, "dark")
        block = dark.split('<LinearGradientBrush x:Key="Elev1Surface"', 1)[1].split("</LinearGradientBrush>", 1)[0]
        stops = re.findall(r'Color="#([0-9A-F]{8})" Offset="([\d.]+)"', block)
        assert [o for _, o in stops] == ["0", "1", "1"]
        assert stops[0][0] == stops[1][0] and stops[0][0].startswith("FF"), "the highlight band is opaque"
        assert stops[2][0] == "FF1F2123", "the elevation colour fills the rest"

