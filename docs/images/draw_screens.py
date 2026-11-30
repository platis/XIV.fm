#!/usr/bin/env python3
"""Redraws the README's settings-window illustrations as SVG.

The layouts and texts follow src/XIV.fm.Plugin/UI (SettingsWindow, OnboardingWindow, SettingsTheme).
They are drawings, not screenshots. Run from the repository root: python3 docs/images/draw_screens.py
"""

import base64
from html import escape
from pathlib import Path

OUT = Path(__file__).resolve().parent
COVERS = OUT / "covers"

ACCENT = "#DEBA73"
ON_ACCENT = "#1C1A14"
SUCCESS = "#52C77A"
NEUTRAL = "#B8BDC7"
TEXT = "#E8E6E1"
MUTED = "#8F9196"
WINDOW = "#1B1B1B"
TITLE = "#262626"
PANEL = "#2B2B2B"
PANEL_BORDER = "#6B6B70"
FRAME = "#333436"
FONT = "Segoe UI, sans-serif"


class Svg:
    def __init__(self, width, height, title):
        self.width, self.height, self.title = width, height, title
        self.parts = []

    def add(self, markup):
        self.parts.append(markup)

    def text(self, x, y, value, size=14, color=TEXT, weight=400, anchor="start"):
        self.add(
            f'<text x="{x}" y="{y}" fill="{color}" font-family="{FONT}" font-size="{size}" '
            f'font-weight="{weight}" text-anchor="{anchor}">{escape(value)}</text>'
        )

    def rect(self, x, y, w, h, fill, rx=4, stroke=None, opacity=1, stroke_opacity=1, width=1):
        stroke_attr = (
            f' stroke="{stroke}" stroke-opacity="{stroke_opacity}" stroke-width="{width}"' if stroke else ""
        )
        self.add(
            f'<rect x="{x}" y="{y}" width="{w}" height="{h}" rx="{rx}" fill="{fill}" '
            f'fill-opacity="{opacity}"{stroke_attr}/>'
        )

    def save(self, name):
        body = "\n  ".join(self.parts)
        svg = (
            f'<svg width="{self.width}" height="{self.height}" viewBox="0 0 {self.width} {self.height}" '
            f'fill="none" xmlns="http://www.w3.org/2000/svg">\n  <title>{escape(self.title)}</title>\n'
            f"  {body}\n</svg>\n"
        )
        (OUT / name).write_text(svg, encoding="utf-8")


def window(title, width, height, tabs=None, active=None):
    svg = Svg(width, height, f"XIV.fm: {title}")
    svg.rect(0.5, 0.5, width - 1, height - 1, WINDOW, rx=6, stroke="#3A3A3A")
    svg.add(f'<path d="M0.5 6.5 A6 6 0 0 1 6.5 0.5 H{width - 6.5} A6 6 0 0 1 {width - 0.5} 6.5 V28 H0.5 Z" fill="{TITLE}"/>')
    svg.text(12, 19, title, size=13)
    svg.text(width - 14, 19, "×", size=15, color=MUTED, anchor="end")
    if tabs:
        x = 12
        for tab in tabs:
            w = len(tab) * 7.6 + 22
            selected = tab == active
            svg.rect(x, 36, w, 24, "#3D3A33" if selected else "#2A2A2A", rx=4)
            if selected:
                svg.rect(x, 57, w, 3, ACCENT, rx=1.5)
            svg.text(x + w / 2, 53, tab, size=13, color=TEXT if selected else MUTED, anchor="middle")
            x += w + 4
        svg.add(f'<path d="M12 61.5 H{width - 12}" stroke="#3A3A3A"/>')
    return svg


def header(svg, y, title, description):
    svg.text(16, y, title, size=17, color=ACCENT, weight=600)
    svg.text(16, y + 21, description, size=13, color=MUTED)


def button(svg, x, y, label, kind="secondary", width=None):
    w = width or len(label) * 7.4 + 24
    if kind == "primary":
        svg.rect(x, y, w, 26, ACCENT, rx=5)
        svg.text(x + w / 2, y + 17.5, label, size=13, color=ON_ACCENT, weight=600, anchor="middle")
    elif kind == "danger":
        svg.rect(x, y, w, 26, "#FF8580", rx=5, opacity=0.08, stroke="#FF8580", stroke_opacity=0.78)
        svg.text(x + w / 2, y + 17.5, label, size=13, color="#FF8580", anchor="middle")
    else:
        svg.rect(x, y, w, 26, "#3A3A3A", rx=5)
        svg.text(x + w / 2, y + 17.5, label, size=13, anchor="middle")
    return w


def badge(svg, x, y, label, color):
    w = len(label) * 6.9 + 14
    svg.rect(x, y, w, 18, color, rx=4, opacity=0.12, stroke=color, stroke_opacity=0.78)
    svg.text(x + w / 2, y + 13, label, size=12, color=color, weight=600, anchor="middle")
    return w


def checkbox(svg, x, y, label, checked=True):
    svg.rect(x, y, 16, 16, FRAME, rx=3)
    if checked:
        svg.add(f'<path d="M{x + 3.5} {y + 8.5} L{x + 6.8} {y + 11.8} L{x + 12.5} {y + 4.5}" stroke="{ACCENT}" stroke-width="2" fill="none"/>')
    svg.text(x + 24, y + 13, label, size=14)


def radio(svg, x, y, label, selected):
    svg.add(f'<circle cx="{x + 8}" cy="{y + 8}" r="8" fill="{FRAME}"/>')
    if selected:
        svg.add(f'<circle cx="{x + 8}" cy="{y + 8}" r="4" fill="{ACCENT}"/>')
    svg.text(x + 22, y + 13, label, size=14)
    return len(label) * 7.5 + 36


def slider(svg, x, y, width, fraction, label):
    svg.rect(x, y, width, 22, FRAME, rx=4)
    knob = x + 4 + (width - 20) * fraction
    svg.rect(knob, y + 3, 12, 16, ACCENT, rx=3)
    svg.text(x + width / 2, y + 16, label, size=13, anchor="middle")


def input_box(svg, x, y, width, hint):
    svg.rect(x, y, width, 26, FRAME, rx=4)
    svg.text(x + 9, y + 17.5, hint, size=13, color=MUTED)


def separator(svg, y, width):
    svg.add(f'<path d="M16 {y}.5 H{width - 16}" stroke="#3A3A3A"/>')


def cover(name):
    data = base64.b64encode((COVERS / name).read_bytes()).decode()
    return f"data:image/jpeg;base64,{data}"


def welcome():
    svg = window("Welcome to XIV.fm", 560, 400)
    svg.text(280, 82, "XIV.fm", size=30, color=ACCENT, weight=700, anchor="middle")
    svg.text(280, 106, "Your soundtrack, above your nameplate.", size=14, color=MUTED, anchor="middle")
    svg.text(280, 158, "Bring your music into Eorzea.", size=19, weight=600, anchor="middle")
    svg.text(280, 190, "XIV.fm shows the song you’re listening to above your character.", size=14, anchor="middle")
    svg.text(280, 210, "You can also discover what nearby listeners are playing.", size=14, anchor="middle")
    svg.rect(60, 236, 440, 40, PANEL, rx=5, stroke=PANEL_BORDER, stroke_opacity=0.5, opacity=0.82)
    svg.text(280, 261, "Your listening card starts private. You can change who sees it anytime.", size=13, color=NEUTRAL, anchor="middle")
    button(svg, 60, 298, "Link Last.fm", "primary", width=440)
    button(svg, 60, 334, "View on GitHub", width=218)
    button(svg, 282, 334, "Maybe later", width=218)
    svg.save("welcome.svg")


def privacy():
    svg = window("XIV.fm", 520, 470, ["Account", "Overlay", "Privacy", "Relays"], "Privacy")
    header(svg, 88, "Who can see your listening card?", "You see other players’ cards only through the audience you share with.")
    choices = [
        ("Private", "Only you see your card. You don’t see other players’ cards.", False),
        ("Public", "Anyone using XIV.fm as Public in your location can see your card, and you can see theirs.", False),
        ("Custom Relays", "Only members of your 2 selected Relays in your location can see your card, and you can see theirs.", True),
    ]
    y = 124
    for title, body, selected in choices:
        svg.rect(16, y, 488, 56, PANEL, rx=5, opacity=0.82, stroke=ACCENT if selected else PANEL_BORDER,
                 stroke_opacity=0.9 if selected else 0.5, width=1.5 if selected else 1)
        svg.add(f'<circle cx="34" cy="{y + 20}" r="7" fill="{FRAME}"/>')
        if selected:
            svg.add(f'<circle cx="34" cy="{y + 20}" r="3.5" fill="{ACCENT}"/>')
        svg.text(50, y + 25, title, size=14, weight=600)
        line = body if len(body) < 74 else body[: body.rfind(" ", 0, 74)]
        svg.text(50, y + 44, line, size=12, color=MUTED)
        if line != body:
            svg.text(50 + len(line) * 5.9 + 3, y + 44, "…", size=12, color=MUTED)
        y += 64
    separator(svg, 324, 520)
    svg.text(16, 348, "Relay audience", size=14, weight=600)
    svg.text(16, 366, "Choose up to five Relays. At least one must stay selected.", size=12, color=MUTED)
    for index, (name, owner) in enumerate([("Static Raid Night", True), ("Coffee FC", False)]):
        row_y = 378 + index * 26
        checkbox(svg, 16, row_y, name)
        badge(svg, 40 + len(name) * 7.6 + 10, row_y - 1, "Owner" if owner else "Member", ACCENT if owner else NEUTRAL)
    separator(svg, 436, 520)
    svg.text(16, 458, "Hidden players", size=14, weight=600)
    svg.save("privacy.svg")


def relays():
    svg = window("XIV.fm", 520, 560, ["Account", "Overlay", "Privacy", "Relays"], "Relays")
    header(svg, 88, "Custom Relays", "Share your card only with groups you choose.")
    svg.text(16, 132, "Join a Relay", size=14, weight=600)
    svg.text(16, 150, "Paste an invitation someone shared with you.", size=12, color=MUTED)
    input_box(svg, 16, 160, 420, "Invitation")
    button(svg, 442, 160, "Join", "primary", width=62)
    separator(svg, 198, 520)
    svg.text(16, 222, "Your Relays", size=14, weight=600)
    svg.rect(104, 208, 60, 20, "#3A3A3A", rx=4)
    svg.text(134, 222, "Refresh", size=12, anchor="middle")
    svg.text(16, 246, "Joined Coffee FC. Your visibility is now Custom Relays.", size=12, color=SUCCESS)
    svg.rect(16, 256, 488, 84, "#1F1F1F", rx=2, stroke="#3A3A3A")
    svg.rect(16, 256, 488, 24, "#2A2A2A", rx=2)
    svg.text(26, 273, "Group", size=13, weight=600)
    svg.text(360, 273, "Access", size=13, weight=600)
    svg.text(432, 273, "Members", size=13, weight=600)
    rows = [("Static Raid Night", "Owner", "6", False), ("Coffee FC", "Member", "12", True)]
    for index, (name, access, count, open_row) in enumerate(rows):
        row_y = 280 + index * 30
        if index % 2:
            svg.rect(17, row_y, 486, 30, "#242424", rx=0)
        arrow_fill = ACCENT if open_row else "#3A3A3A"
        svg.rect(26, row_y + 6, 18, 18, arrow_fill, rx=3)
        glyph = "▼" if open_row else "▶"
        svg.text(35, row_y + 19, glyph, size=9, color=ON_ACCENT if open_row else TEXT, anchor="middle")
        svg.text(52, row_y + 20, name, size=14)
        svg.text(360, row_y + 20, access, size=14, color=ACCENT if access == "Owner" else TEXT)
        svg.text(432, row_y + 20, count, size=14)
    svg.text(16, 370, "Coffee FC", size=15, weight=600)
    badge(svg, 96, 357, "Member", NEUTRAL)
    svg.text(16, 394, "Members", size=13, color=MUTED)
    svg.text(186, 394, "12", size=13)
    svg.text(16, 418, "Members", size=14, weight=600)
    svg.rect(16, 426, 488, 66, "#1F1F1F", rx=2, stroke="#3A3A3A")
    members = [("moogle_beats", True), ("chocobo_dj", False)]
    for index, (name, owner) in enumerate(members):
        row_y = 426 + index * 22
        if index % 2:
            svg.rect(17, row_y, 486, 22, "#242424", rx=0)
        svg.text(26, row_y + 16, name, size=13)
        if owner:
            badge(svg, 26 + len(name) * 7.2 + 8, row_y + 2, "Owner", ACCENT)
    svg.text(26, 486, "…", size=13, color=MUTED)
    separator(svg, 500, 520)
    button(svg, 16, 514, "Leave Relay", "danger")
    svg.save("relays.svg")


def overlay():
    svg = window("XIV.fm", 520, 520, ["Account", "Overlay", "Privacy", "Relays"], "Overlay")
    header(svg, 88, "Listening cards", "Each kind of card has its own settings; they appear only while that kind is shown.")
    checkbox(svg, 16, 124, "Show listening cards")
    svg.text(16, 162, "Hiding cards doesn’t change your privacy setting.", size=12, color=MUTED)
    svg.text(16, 192, "Preview", size=14)
    x = 82
    x += radio(svg, x, 179, "My card", True)
    radio(svg, x, 179, "Other players", False)
    svg.add(
        '<defs><linearGradient id="preview-bg" x1="16" y1="0" x2="504" y2="0" gradientUnits="userSpaceOnUse">'
        '<stop offset="0" stop-color="#1A1F24"/><stop offset="1" stop-color="#EDEFEB"/></linearGradient>'
        '<clipPath id="preview-art"><rect x="0" y="0" width="55.2" height="55.2" rx="3"/></clipPath></defs>'
    )
    svg.rect(16, 206, 488, 136, "url(#preview-bg)", rx=2)
    card_x, card_y = 142, 236
    svg.add(f'<g transform="translate({card_x} {card_y})">')
    svg.rect(0, 0, 236, 75.2, PANEL, rx=5, opacity=0.6)
    svg.rect(0.5, 0.5, 235, 74.2, "none", rx=4.5, stroke="white", stroke_opacity=0.14)
    svg.add(f'<g transform="translate(10 10)"><image width="55.2" height="55.2" clip-path="url(#preview-art)" href="{cover("felt.jpg")}"/></g>')
    svg.text(75.2, 44.6, "Mexican Bandits", size=21.6, color="white", weight=700)
    svg.text(75.2, 65.2, "Felt", size=19.2, color="#B3B5BA")
    svg.add("</g>")
    checkbox(svg, 16, 360, "Show my card")
    svg.text(16, 404, "Background opacity", size=14)
    slider(svg, 16, 412, 488, 0.55, "60%")
    svg.text(16, 456, "Size", size=14)
    slider(svg, 16, 464, 488, 0.5, "100%")
    svg.save("overlay.svg")


if __name__ == "__main__":
    welcome()
    privacy()
    relays()
    overlay()
