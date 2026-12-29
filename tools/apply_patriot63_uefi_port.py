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

    block = replace_once(
        block,
        "        if (Screen->TimeoutSeconds == -1) {\n",
        "        if (Screen->TimeoutSeconds == -1 && !Patriot63ControllerEnabled) {\n",
        "blank-screen wait guard",
    )

    poll_anchor = (
        "            // read key press or pointer event (and wait for them if applicable)\n"
        "            if (PointerEnabled) {\n"
        "                PointerStatus = pdUpdateState();\n"
        "            }\n"
        "            Status = refit_call2_wrapper(ST->ConIn->ReadKeyStroke, ST->ConIn, &key);\n"
        "            if (Status == EFI_SUCCESS) {\n"
    )
    poll_replacement = (
        "            // read key press or pointer event (and wait for them if applicable)\n"
        "            if (PointerEnabled) {\n"
        "                PointerStatus = pdUpdateState();\n"
        "            }\n"
        "            Status = refit_call2_wrapper(ST->ConIn->ReadKeyStroke, ST->ConIn, &key);\n"
        "            if (Status != EFI_SUCCESS && PointerStatus != EFI_SUCCESS &&\n"
        "                Patriot63ControllerEnabled && Patriot63Poll(&key)) {\n"
        "                Status = EFI_SUCCESS;\n"
        "            }\n"
        "            if (Status == EFI_SUCCESS) {\n"
    )
    block = replace_once(block, poll_anchor, poll_replacement, "main-menu input poll")

    wait_anchor = (
        "                    UINTN ElapsCount = 1;\n"
        "\n"
        "                    UINTN Input = WaitForInput(1000); // 1s Timeout\n"
        "\n"
        "                    if (Input == INPUT_KEY || Input == INPUT_POINTER) {\n"
        "                        continue;\n"
        "                    } else if (Input == INPUT_TIMEOUT) {\n"
        "                        ElapsCount = 10; // always counted as 1s to end of the timeout\n"
        "                    }\n"
    )
    wait_replacement = (
        "                    UINTN ElapsCount = Patriot63ControllerEnabled ? 0 : 1;\n"
        "                    UINTN WaitMilliseconds = Patriot63ControllerEnabled ? 20 : 1000;\n"
        "                    UINTN Input = WaitForInput(WaitMilliseconds);\n"
        "\n"
        "                    if (Input == INPUT_KEY || Input == INPUT_POINTER) {\n"
        "                        continue;\n"
        "                    } else if (Input == INPUT_TIMEOUT) {\n"
        "                        if (Patriot63ControllerEnabled) {\n"
        "                            Patriot63ElapsedMs += WaitMilliseconds;\n"
        "                            ElapsCount = Patriot63ElapsedMs / 100;\n"
        "                            Patriot63ElapsedMs %= 100;\n"
        "                        } else {\n"
        "                            ElapsCount = 10;\n"
        "                        }\n"
        "                    }\n"
    )
    block = replace_once(block, wait_anchor, wait_replacement, "controller-aware timed wait")

    block = replace_once(
        block,
        "                    WaitForInput(0);\n",
        "                    WaitForInput(Patriot63ControllerEnabled ? 20 : 0);\n",
        "controller-aware indefinite wait",
    )

    block = replace_once(
        block,
        "        LOG(3, LOG_LINE_NORMAL, L\"Returning %d from RunGenericMenu()\", MenuExit);\n"
        "        return MenuExit;\n",
        "        LOG(3, LOG_LINE_NORMAL, L\"Returning %d from RunGenericMenu()\", MenuExit);\n"
        "        if (Patriot63MainMenu)\n"
        "            Patriot63End();\n"
        "        return MenuExit;\n",
        "RunGenericMenu cleanup",
    )

    menu = menu[:start] + block + menu[end:]
    menu_path.write_text(menu, encoding="utf-8")

    print(f"Applied experimental Patriot 6.3 sync runtime to pinned rEFInd {actual}")
    print("Modes: F1-F4 synchronous only; F5-F6 disabled; display switching disabled.")


if __name__ == "__main__":
    main()
