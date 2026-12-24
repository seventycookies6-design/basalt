"""Tier 1: what Send feedback would send (#480), from the real C# through the model probe."""

from __future__ import annotations

from core.model_probe import probe


def draft(*edits: dict) -> list[dict]:
    """One draft; the payload Send would post after each set of edits."""
    return probe({"cmd": "feedback", "steps": list(edits)})["payloads"]


def test_no_email_and_no_diagnostics_unless_asked_for():
    plain, = draft({"description": "It stopped.", "diagnostics": "a bundle"})
    assert plain["email"] == "" and plain["diagnostics"] == ""
    ticked, = draft({"description": "It stopped.", "diagnostics": "a bundle", "include": True})
    assert ticked["diagnostics"] == "a bundle"


def test_a_retry_keeps_its_id_and_a_changed_report_gets_a_new_one():
    first, again, edited = draft({"description": "It stopped."}, {}, {"description": "It stopped twice."})
    assert first["id"] == again["id"]
    assert edited["id"] != first["id"]


def test_only_the_servers_own_answer_counts_as_sent():
    outcomes = probe({"cmd": "feedback-outcomes",
                      "answers": [[200, True], [200, False], [404, False], [503, False], [429, False]]})
    assert outcomes["outcomes"] == ["Sent", "Failed", "Unavailable", "Unavailable", "TooMany"]
