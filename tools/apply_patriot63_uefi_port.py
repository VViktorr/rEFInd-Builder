#!/usr/bin/env python3
"""Apply the Builder-owned Patriot 6.3 adapter to a disposable pinned rEFInd checkout.

This script is used only by the experimental CI job. It never writes changes to
the Builder repository's rEFInd submodule gitlink or to the reference project.
"""
from __future__ import annotations

import json
import shutil
import subprocess
import sys
from pathlib import Path


ROOT = Path(__file__).resolve().parents[1]
UPSTREAM = ROOT / "third_party" / "refind"
UPSTREAM_REFIND = UPSTREAM / "refind"
FIRMWARE = ROOT / "firmware" / "patriot63"

def fail(message: str) -> "NoReturn":
    raise SystemExit(f"Patriot 6.3 patch refused: {message}")


def git_head(path: Path) -> str:
    completed = subprocess.run(
        ["git", "-C", str(path), "rev-parse", "HEAD"],
        check=True,
        text=True,
        capture_output=True,
    )
    return completed.stdout.strip()


def replace_once(text: str, old: str, new: str, label: str) -> str:
    count = text.count(old)
    if count != 1:
        fail(f"expected exactly one {label} anchor, found {count}")
    return text.replace(old, new, 1)


def insert_after_line_containing(text: str, marker: str, inserted_lines: list[str], label: str) -> str:
    lines = text.splitlines(keepends=True)
    matches = [index for index, line in enumerate(lines) if marker in line]
    if len(matches) != 1:
        fail(f"expected exactly one {label} line, found {len(matches)}")
    index = matches[0]
    indent = lines[index][: len(lines[index]) - len(lines[index].lstrip(" \t"))]
    addition = [indent + line + "\n" for line in inserted_lines]
    lines[index + 1:index + 1] = addition
    return "".join(lines)


def replace_line_with(text: str, marker: str, replacement_lines: list[str], label: str) -> str:
    lines = text.splitlines(keepends=True)
    matches = [index for index, line in enumerate(lines) if marker in line]
    if len(matches) != 1:
        fail(f"expected exactly one {label} line, found {len(matches)}")
    index = matches[0]
    indent = lines[index][: len(lines[index]) - len(lines[index].lstrip(" \t"))]
    newline = "\r\n" if lines[index].endswith("\r\n") else "\n"
    lines[index:index + 1] = [indent + item + newline for item in replacement_lines]
    return "".join(lines)


def insert_after_following_line(
    text: str,
    after_marker: str,
    line_marker: str,
    inserted_lines: list[str],
    label: str,
) -> str:
    lines = text.splitlines(keepends=True)
    starts = [index for index, line in enumerate(lines) if after_marker in line]
    if len(starts) != 1:
        fail(f"expected exactly one {label} context line, found {len(starts)}")
    start = starts[0]
    matches = [
        index for index in range(start + 1, len(lines))
        if line_marker in lines[index]
    ]
    if not matches:
        fail(f"could not find {label} insertion line")
    index = matches[0]
    indent = lines[index][: len(lines[index]) - len(lines[index].lstrip(" \t"))]
    newline = "\r\n" if lines[index].endswith("\r\n") else "\n"
    lines[index + 1:index + 1] = [indent + item + newline for item in inserted_lines]
    return "".join(lines)


def main() -> None:
    lock_path = ROOT / "third_party" / "refind.lock.json"
    lock = json.loads(lock_path.read_text(encoding="utf-8"))
    expected = lock["components"]["refind"]["commit"]
    actual = git_head(UPSTREAM)
    if actual != expected:
        fail(f"upstream pin mismatch (expected {expected}, found {actual})")

    for name in ("patriot63_runtime.h", "patriot63_runtime.c", "patriot63_uefi.h"):
        source = FIRMWARE / name
        target = UPSTREAM_REFIND / name
        if not source.is_file():
            fail(f"missing Builder firmware source: {source}")
        shutil.copyfile(source, target)

    makefile_path = UPSTREAM_REFIND / "Makefile"
    makefile = makefile_path.read_text(encoding="utf-8")
    makefile = replace_once(
        makefile,
        "                  screen.o\n",
        "                  screen.o patriot63_runtime.o\n",
        "rEFInd object-list",
    )
    makefile_path.write_text(makefile, encoding="utf-8")

    menu_path = UPSTREAM_REFIND / "menu.c"
    menu = menu_path.read_text(encoding="utf-8")
    menu = replace_once(
        menu,
        '#include "global.h"\n',
        '#include "global.h"\n#include "patriot63_uefi.h"\n',
        "menu include",
    )

    start = menu.index("UINTN RunGenericMenu(")
    # Use the next top-level section marker rather than depending on the
    # upstream's brace-comment whitespace.
    end_marker = "// text-mode generic style"
    end = menu.index(end_marker, start)
    block = menu[start:end]

    block = replace_once(
        block,
        "    SCROLL_STATE State;\n",
        "    BOOLEAN Patriot63MainMenu = (Screen == &MainMenu);\n"
        "    BOOLEAN Patriot63ControllerEnabled = FALSE;\n"
        "    UINTN Patriot63ElapsedMs = 0;\n"
        "    SCROLL_STATE State;\n",
        "RunGenericMenu local-state",
    )

    block = insert_after_line_containing(
        block,
        "Running menu screen:",
        [
            "if (Patriot63MainMenu && Screen->TimeoutSeconds != -1)",
            "    Patriot63ControllerEnabled = Patriot63Begin();",
        ],
        "RunGenericMenu initialization",
    )

    block = replace_line_with(
        block,
        "if (Screen->TimeoutSeconds == -1)",
        ["if (Screen->TimeoutSeconds == -1 && !Patriot63ControllerEnabled) {"],
        "blank-screen wait guard",
    )

    block = insert_after_following_line(
        block,
        "read key press or pointer event",
        "ReadKeyStroke, ST->ConIn, &key",
        [
            "if (Status != EFI_SUCCESS && PointerStatus != EFI_SUCCESS &&",
            "    Patriot63ControllerEnabled && Patriot63Poll(&key)) {",
            "    Status = EFI_SUCCESS;",
            "}",
        ],
        "main-menu input poll",
    )

    block = replace_line_with(
        block,
        "UINTN ElapsCount = 1;",
        ["UINTN ElapsCount = Patriot63ControllerEnabled ? 0 : 1;"],
        "controller-aware timer accumulator",
    )
    block = replace_line_with(
        block,
        "UINTN Input = WaitForInput(1000);",
        [
            "UINTN WaitMilliseconds = Patriot63ControllerEnabled ? 20 : 1000;",
            "UINTN Input = WaitForInput(WaitMilliseconds);",
        ],
        "controller-aware timed wait",
    )
    block = replace_line_with(
        block,
        "ElapsCount = 10;",
        [
            "if (Patriot63ControllerEnabled) {",
            "    Patriot63ElapsedMs += WaitMilliseconds;",
            "    ElapsCount = Patriot63ElapsedMs / 100;",
            "    Patriot63ElapsedMs %= 100;",
            "} else {",
            "    ElapsCount = 10;",
            "}",
        ],
        "controller-aware elapsed time",
    )
    block = replace_line_with(
        block,
        "WaitForInput(0);",
        ["WaitForInput(Patriot63ControllerEnabled ? 20 : 0);"],
        "controller-aware indefinite wait",
    )
    block = insert_after_line_containing(
        block,
        "Returning %d from RunGenericMenu()",
        ["if (Patriot63MainMenu)", "    Patriot63End();"],
        "RunGenericMenu cleanup",
    )

    menu = menu[:start] + block + menu[end:]
    menu_path.write_text(menu, encoding="utf-8")

    print(f"Applied experimental Patriot 6.3 sync runtime to pinned rEFInd {actual}")
    print("Modes: F1-F4 synchronous only; F5-F6 disabled; display switching disabled.")


if __name__ == "__main__":
    main()
