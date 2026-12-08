"""The local check slots: named Windows mutexes Hearthpulse.LocalCheck.<i>, shared with tools/dev/check.ps1 and
tools/bgsim/sync.ps1 (through tools/dev/LocalCheckGate.psm1, which follows this file).

Builds, tests and UI renders of the worktrees on one desktop each take a slot: SLOTS run at once while Hearthstone is
closed, each on every logical core (at Idle priority the system shares them; splitting the cores among the slots
finished three full checks later, 266-325 s against 186-235 s, 2026-12-08); while the game runs only slot 0 is handed
out, with two workers, and a holder that started before the game keeps its slot. Used by the visual-check render.py and
tools/visual/visual_check.py; loaded by file path. A no-op off Windows.

The holder of slot i writes who it is to Hearthpulse.LocalCheck.<i>.json in the temp folder (pid, worktree, command,
start, deadline, workers); a waiter prints the holders once. Every step of a holder runs under a time limit (run():
the process tree is killed past it) and moves the deadline in the record. A waiter stops waiting and runs beside a
holder that is past its deadline by GRACE, or beside holders that left no record after UNRECORDED_LIMIT. A dead
holder needs nothing: Windows hands its mutex over as abandoned.

scratch() is where the dev tools keep what they make (build outputs, data copies, renders, test temp files and
results): HEARTHPULSE_SCRATCH, else .hp-cache beside the main checkout, one folder for every worktree of the
repository, on the repository's drive instead of the system drive's %TEMP%. tools/dev/clean-scratch.ps1 empties it of
what nothing has touched for days. LocalCheckGate.psm1's Get-ScratchPath gives the same folder.
"""
import contextlib
import ctypes
import json
import os
import subprocess
import sys
import tempfile
import time
from pathlib import Path

NAME = os.environ.get("HEARTHPULSE_GATE", "Hearthpulse.LocalCheck")  # another name only in the tool tests
SLOTS = 3  # checks at once with the game closed: three scoped checks 33 s together against 58-61 s one by one
GAME_WORKERS = 2  # workers of a check that starts while Hearthstone runs
WAIT_OBJECT_0 = 0x0
WAIT_ABANDONED = 0x80  # the previous owner exited without releasing it: the mutex is ours now
WAIT_TIMEOUT = 0x102
SLICE_MS = 15_000  # how often a waiter looks at the holders' records
GRACE = 120  # seconds past a holder's deadline before a waiter runs beside it
UNRECORDED_LIMIT = 3600  # seconds a waiter waits for holders that left no record (an old script, a manual wrapper)
TIMED_OUT = 124  # run()'s exit code for a process killed at its time limit (as coreutils timeout)
REPO = Path(__file__).resolve().parents[2]
SCRATCH_NAME = ".hp-cache"


def scratch(*parts: str) -> Path:
    """The dev tools' scratch folder (see the module docstring) joined with parts; not created here."""
    root = os.environ.get("HEARTHPULSE_SCRATCH")
    if root:
        return Path(root).resolve().joinpath(*parts)
    main = REPO
    try:
        common = subprocess.run(["git", "-C", str(REPO), "rev-parse", "--path-format=absolute", "--git-common-dir"],
                                capture_output=True, text=True, timeout=30)
        if common.returncode == 0 and common.stdout.strip():
            main = Path(common.stdout.strip()).resolve().parent
    except (OSError, subprocess.TimeoutExpired):
        pass
    return main.parent.joinpath(SCRATCH_NAME, *parts)


def kernel32():
    """kernel32 with the calls typed, or None off Windows."""
    if sys.platform != "win32":
        return None
    from ctypes import wintypes
    api = ctypes.WinDLL("kernel32", use_last_error=True)
    api.CreateMutexW.argtypes = [wintypes.LPVOID, wintypes.BOOL, wintypes.LPCWSTR]
    api.CreateMutexW.restype = wintypes.HANDLE
    api.WaitForSingleObject.argtypes = [wintypes.HANDLE, wintypes.DWORD]
    api.WaitForSingleObject.restype = wintypes.DWORD
    api.WaitForMultipleObjects.argtypes = [wintypes.DWORD, ctypes.POINTER(wintypes.HANDLE), wintypes.BOOL, wintypes.DWORD]
    api.WaitForMultipleObjects.restype = wintypes.DWORD
    api.ReleaseMutex.argtypes = [wintypes.HANDLE]
    api.ReleaseMutex.restype = wintypes.BOOL
    api.CloseHandle.argtypes = [wintypes.HANDLE]
    api.CloseHandle.restype = wintypes.BOOL
    return api


def last_error():
    """The calling thread's last Win32 error; 0 where ctypes has no get_last_error (off Windows, in tests)."""
    get = getattr(ctypes, "get_last_error", None)
    return get() if get else 0


def pid_alive(pid: int) -> bool:
    if sys.platform == "win32":
        from ctypes import wintypes
        api = ctypes.WinDLL("kernel32", use_last_error=True)
        api.OpenProcess.restype = wintypes.HANDLE
        handle = api.OpenProcess(0x1000, False, pid)  # PROCESS_QUERY_LIMITED_INFORMATION
        if not handle:
            return False
        try:
            code = wintypes.DWORD()
            return bool(api.GetExitCodeProcess(handle, ctypes.byref(code))) and code.value == 259  # STILL_ACTIVE
        finally:
            api.CloseHandle(handle)
    try:
        os.kill(pid, 0)
    except ProcessLookupError:
        return False
    except PermissionError:
        return True
    return True


def game_running() -> bool:
    if sys.platform != "win32":
        return False
    try:
        found = subprocess.run(["tasklist", "/FI", "IMAGENAME eq Hearthstone.exe", "/NH"], capture_output=True,
                               text=True, timeout=30, check=False)
    except (OSError, subprocess.TimeoutExpired):
        return False
    return "hearthstone.exe" in found.stdout.lower()


def worktree() -> str:
    try:
        top = subprocess.run(["git", "rev-parse", "--show-toplevel"], capture_output=True, text=True, timeout=10)
        if top.returncode == 0 and top.stdout.strip():
            return top.stdout.strip()
    except (OSError, subprocess.TimeoutExpired):
        pass
    return os.getcwd()


def holder_path(slot: int) -> Path:
    return Path(tempfile.gettempdir()) / f"{NAME}.{slot}.json"


def read_record(slot: int) -> dict | None:
    try:
        record = json.loads(holder_path(slot).read_text(encoding="utf-8-sig"))
    except (OSError, ValueError):
        return None
    return record if isinstance(record, dict) and isinstance(record.get("pid"), int) else None


def live_records(slots: int) -> list[dict | None]:
    """Each slot's record, None where there is none or its process has ended."""
    records = [read_record(slot) for slot in range(slots)]
    return [r if r is not None and pid_alive(r["pid"]) else None for r in records]


def write_record(slot: int, record: dict) -> None:
    path = holder_path(slot)
    temporary = path.with_name(f"{path.name}.{os.getpid()}.tmp")
    temporary.write_text(json.dumps(record), encoding="utf-8")
    os.replace(temporary, path)


def share(game: bool, cores: int) -> int:
    """Workers for a new holder: GAME_WORKERS beside the game, else every core."""
    return min(GAME_WORKERS, cores) if game else cores


def describe(record: dict | None, now: float) -> str:
    if record is None:
        return "a holder that left no record (an old script or a manual wrapper)"
    started = float(record.get("started", now))
    deadline = float(record.get("deadline", now))
    return (f"pid {record['pid']} in {record.get('worktree', '?')}, {record.get('command', '?')}; "
            f"since {time.strftime('%H:%M:%S', time.localtime(started))} ({(now - started) / 60:.0f} min), "
            f"its current step ends by {time.strftime('%H:%M:%S', time.localtime(deadline))}")


def stale(records: list[dict | None], now: float, waited: float) -> str | None:
    """Why a waiter may stop waiting for the slots' holders (live records only), or None while it should wait on."""
    for record in records:
        if record is not None and now - float(record.get("deadline", now)) > GRACE:
            return f"pid {record['pid']} is {(now - float(record['deadline'])) / 60:.0f} min past its deadline"
    if any(record is None for record in records) and waited >= UNRECORDED_LIMIT:
        return f"a holder left no record and {waited / 60:.0f} min have passed"
    return None


class Holder:
    """A slot's owner (slot None: running beside stale holders); extend() moves its deadline before each step."""

    def __init__(self, slot: int | None, command: str, workers: int):
        self.slot = slot
        self.workers = workers
        now = time.time()
        self.record = {"pid": os.getpid(), "worktree": worktree() if slot is not None else "", "command": command,
                       "started": now, "deadline": now, "workers": workers}

    def extend(self, seconds: float) -> None:
        if self.slot is None:
            return
        self.record["deadline"] = time.time() + seconds
        with contextlib.suppress(OSError):
            write_record(self.slot, self.record)

    def clear(self) -> None:
        if self.slot is not None and (read_record(self.slot) or {}).get("pid") == os.getpid():
            with contextlib.suppress(OSError):
                holder_path(self.slot).unlink()


def acquire(api, handles: list) -> int | None:
    """Takes a free slot (its index), waiting when all are held; None when a holder is stale and the caller runs
    beside it."""
    for slot, handle in enumerate(handles):
        state = api.WaitForSingleObject(handle, 0)
        if state in (WAIT_OBJECT_0, WAIT_ABANDONED):
            return slot
        if state != WAIT_TIMEOUT:
            raise OSError(last_error(), f"waiting for {NAME}.{slot} failed ({state:#x})")
    now = time.time()
    print(f"Waiting for a free check slot ({len(handles)} in use):", flush=True)
    for record in live_records(len(handles)):
        print(f"  {describe(record, now)}", flush=True)
    array = (ctypes.c_void_p * len(handles))(*handles)
    began = time.monotonic()
    while (state := api.WaitForMultipleObjects(len(handles), array, False, SLICE_MS)) == WAIT_TIMEOUT:
        reason = stale(live_records(len(handles)), time.time(), time.monotonic() - began)
        if reason:
            print(f"Not waiting any longer ({reason}); running beside it.", flush=True)
            return None
    if WAIT_OBJECT_0 <= state < WAIT_OBJECT_0 + len(handles):
        return state - WAIT_OBJECT_0
    if WAIT_ABANDONED <= state < WAIT_ABANDONED + len(handles):
        return state - WAIT_ABANDONED
    raise OSError(last_error(), f"waiting for {NAME} failed ({state:#x})")


@contextlib.contextmanager
def held(command: str = "", timeout: float = 3600, workers: int | None = None):
    """Holds a check slot for the block and records the holder; yields the Holder (workers to use, extend() per step).
    `workers` overrides share()."""
    api = kernel32()
    if api is None:
        yield Holder(None, command, workers or os.cpu_count() or 2)
        return
    game = game_running()
    count = 1 if game else SLOTS  # beside the game only slot 0: a check that started before keeps its own
    handles = []
    try:
        for slot in range(count):
            handle = api.CreateMutexW(None, False, f"{NAME}.{slot}")
            if not handle:
                raise OSError(last_error(), f"CreateMutexW({NAME}.{slot}) failed")
            handles.append(handle)
        slot = acquire(api, handles)
        holder = Holder(slot, command or " ".join(sys.argv), workers or share(game, os.cpu_count() or 2))
        holder.extend(timeout)
        try:
            yield holder
        finally:
            holder.clear()
            if slot is not None:
                api.ReleaseMutex(handles[slot])
    finally:
        for handle in handles:
            api.CloseHandle(handle)


@contextlib.contextmanager
def exclusive(suffix: str, timeout: float = 3600):
    """One process at a time on something every worktree shares (the mutex NAME.<suffix>); waits up to `timeout`."""
    api = kernel32()
    if api is None:
        yield
        return
    handle = api.CreateMutexW(None, False, f"{NAME}.{suffix}")
    if not handle:
        raise OSError(last_error(), f"CreateMutexW({NAME}.{suffix}) failed")
    try:
        state = api.WaitForSingleObject(handle, 0)
        if state == WAIT_TIMEOUT:
            print(f"Waiting for another worktree's use of {suffix}...", flush=True)
            state = api.WaitForSingleObject(handle, int(timeout * 1000))
        if state not in (WAIT_OBJECT_0, WAIT_ABANDONED):
            raise OSError(last_error(), f"waiting for {NAME}.{suffix} failed ({state:#x})")
        try:
            yield
        finally:
            api.ReleaseMutex(handle)
    finally:
        api.CloseHandle(handle)


def kill_tree(process: subprocess.Popen) -> None:
    if sys.platform == "win32":
        subprocess.run(["taskkill", "/T", "/F", "/PID", str(process.pid)], capture_output=True, check=False)
    else:
        process.kill()


def run(command: list[str], timeout: float, holder: Holder | None = None, **popen) -> int:
    """Runs command, killing its process tree past timeout seconds (exit code TIMED_OUT, with a line saying so)."""
    if holder is not None:
        holder.extend(timeout + 60)
    process = subprocess.Popen(command, **popen)
    try:
        return process.wait(timeout)
    except subprocess.TimeoutExpired:
        kill_tree(process)
        process.wait()
        print(f"{' '.join(command[:4])}...: no exit after {timeout / 60:.0f} min, process tree killed", flush=True)
        return TIMED_OUT
