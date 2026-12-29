"""Tier 5: theme probe."""

from __future__ import annotations
import re
from pathlib import Path
import pytest
from config import APP_EXE, DESKTOP_DIR, SERVER_DIR, TEST_BLOCK_APP, WEBSITE_DIR
from ._helpers import THEME_PROBE

class TestTheThemeActuallySwitchesF21:
    """
    The one F21 test that is not source text.

    Every other test in this file reads the XAML and the C# and checks that the
    right words are in the right places. All of them passed against a
    ThemeService that did nothing at all: it looked for the merged dictionary
    with

        merged.FirstOrDefault(d => d.Source == DarkTokens)

    where DarkTokens is an absolute pack URI, while App.xaml merges the
    dictionary with a *relative* Source ("Styles/Tokens.xaml").
    ResourceDictionary.Source hands back exactly the Uri that was set on it, so
    the two never compared equal, the lookup found nothing, the swap logged
    "theme not switched" and returned, and Settings -> Appearance moved a radio
    button and changed no pixels. Source tests cannot see that, and neither can
    a probe that merges the dictionaries itself with pack URIs -- it builds the
    equality the app does not have.

    So this runs the real App.xaml. `automation/probe/ThemeProbe` creates the
    app's own Application subclass, calls InitializeComponent() to merge exactly
    what App.xaml merges in exactly the way it spells it, asks ThemeService to
    switch, and prints what each resource resolves to. No window is created and
    nothing is shown, so it is safe to run beside a UI suite.

    Proven to fail first: restoring the Uri-equality line above makes
    test_switching_to_light_changes_every_colour fail with Bg still #FF141517.
    """

    PROBE = THEME_PROBE

    #: A few tokens whose two themes are far apart, with their values from
    #: design/tokens.json. If these are right, the dictionary really was swapped.
    EXPECTED_DARK = {"Bg": "#FF141517", "Ink": "#FFEDEDEB", "Primary": "#FF3AA892"}
    EXPECTED_LIGHT = {"Bg": "#FFECEBE7", "Ink": "#FF1C1D1F", "Primary": "#FF0C6B5C"}

    @pytest.fixture()
    def probe(self, theme_probe):
        return theme_probe

    def test_the_app_starts_dark(self, probe):
        assert probe["start"]["isLight"] is False
        for key, value in self.EXPECTED_DARK.items():
            assert probe["start"][key] == value, f"{key} is wrong before any switch"

    def test_switching_to_light_changes_every_colour(self, probe):
        """The check the whole feature rests on: the resources really change."""
        assert probe["light"]["isLight"] is True, \
            "ThemeService reported no switch -- it did not find the dictionary to replace"
        for key, value in self.EXPECTED_LIGHT.items():
            assert probe["light"][key] == value, (
                f"{key} is still {probe['light'][key]} after Apply(Light) -- the merged "
                f"Tokens dictionary was not swapped")

        changed = sum(1 for key, value in probe["start"].items()
                      if key != "isLight" and probe["light"][key] != value)
        assert changed >= 14, (
            f"only {changed} resources changed; the light theme redefines all of them")

    def test_switching_back_to_dark_restores_every_colour(self, probe):
        for key, value in probe["start"].items():
            assert probe["dark"][key] == value, \
                f"{key} did not come back to its dark value"

    def test_the_shield_glyphs_are_recoloured_too(self, probe):
        """
        The case a DynamicResource cannot serve: these brushes are inside
        DrawingImages, which are Freezables, so the dictionary is reloaded. If
        the reload is skipped the glyphs keep the dark theme's colours -- and a
        text-muted glyph on a light surface is close to invisible.
        """
        assert probe["start"]["glyphSoft"] == "#FFAEB0B3"
        assert probe["light"]["glyphSoft"] == "#FF54565A", \
            "the Soft glyph kept its dark colour; ShieldGlyphs.xaml was not reloaded"
        assert probe["light"]["glyphFirm"] == "#FF0C6B5C"
        assert probe["dark"]["glyphSoft"] == "#FFAEB0B3"

    def test_the_heatmap_ramp_follows_the_theme(self, probe):
        """Mixed in code from surface-2 and primary, so it has to re-read them."""
        assert probe["start"]["heatTop"] == "#FF3AA892"
        assert probe["light"]["heatTop"] == "#FF0C6B5C", \
            "the heatmap's top step is still the dark theme's primary"

