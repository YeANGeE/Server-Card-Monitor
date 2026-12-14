#!/usr/bin/python3
import sys
import concurrent.futures
import hashlib
import re
import ctypes as C
import fcntl
import json
import os
from pathlib import Path
import pwd
import socket
import subprocess
import time


ROOT = Path(__file__).resolve().parent
STATE = ROOT / ("state-" + socket.gethostname())
SNAPSHOT = STATE / "cards.json"
PERIOD = 30


class Utilization(C.Structure):
    _fields_ = [("gpu", C.c_uint), ("memory", C.c_uint)]


class MemoryV2(C.Structure):
    _fields_ = [("version", C.c_uint)] + [(name, C.c_uint64) for name in ("total", "reserved", "free", "used")]


class ProcessInfo(C.Structure):
    _fields_ = [("pid", C.c_uint), ("used", C.c_uint64), ("gpu_instance", C.c_uint), ("compute_instance", C.c_uint)]


def check(code):
    if code:
        raise RuntimeError("NVML status " + str(code))


def process_ids(read, handle):
    size = 64
    while True:
        processes = (ProcessInfo * size)()
        count = C.c_uint(size)
        result = read(handle, C.byref(count), processes)
        if result == 7:  # NVML_ERROR_INSUFFICIENT_SIZE
            size = max(size * 2, count.value + 8)
            continue
        check(result)
        return {p.pid for p in processes[:count.value]}


SCRIPT_SUFFIXES = {
    "bash": {".sh", ".bash"}, "sh": {".sh"}, "dash": {".sh"}, "zsh": {".sh", ".zsh"},
    "node": {".js", ".cjs", ".mjs"}, "nodejs": {".js", ".cjs", ".mjs"},
    "Rscript": {".r"}, "julia": {".jl"}, "perl": {".pl"}, "ruby": {".rb"}, "php": {".php"},
}
PYTHON_FLAG = re.compile(r"-(?:[bBEsSIPquvx]+|O{1,2})$")


def script_name(proc, executable):
    python = re.fullmatch(r"python(?:\d+(?:\.\d+)*)?", executable)
    suffixes = {".py", ".pyw"} if python else SCRIPT_SUFFIXES.get(executable)
    if not suffixes:
        return None
    try:
        with (proc / "cmdline").open("rb") as command:
            args = command.read(8192).split(b"\0")[1:-1]
    except OSError:
        return None
    for raw in args:
        arg = os.fsdecode(raw)
        if python and PYTHON_FLAG.fullmatch(arg):
            continue
        if arg.startswith("-"):
            return None
        name = Path(arg).name
        return name if Path(name).suffix.lower() in suffixes else None
    return None


def process_name(proc):
    try:
        name = Path(os.readlink(proc / "exe")).name
        if name.endswith(" (deleted)"):
            name = name[:-len(" (deleted)")]
    except OSError:
        try:
            name = (proc / "comm").read_text(encoding="utf-8", errors="replace")
        except OSError:
            return None
    name = name.rstrip("\n")
    name = script_name(proc, name) or name
    return "".join(char if char.isprintable() else " " for char in name).strip() or None


def process_owner(proc, names):
    try:
        lines = (proc / "status").read_text(encoding="utf-8", errors="replace").splitlines()
        uid = int(next(line.split()[2] for line in lines if line.startswith("Uid:")))
    except (OSError, StopIteration, IndexError, ValueError):
        return None
    if uid not in names:
        try:
            names[uid] = pwd.getpwuid(uid).pw_name
        except KeyError:
            names[uid] = "UID " + str(uid)
    return names[uid]


def probe():
    lib = C.CDLL("libnvidia-ml.so.1")
    check(lib.nvmlInit_v2())
    try:
        count = C.c_uint()
        check(lib.nvmlDeviceGetCount_v2(C.byref(count)))
        cards, names, processes = [], {}, {}
        for i in range(count.value):
            handle, util, mem = C.c_void_p(), Utilization(), MemoryV2()
            mem.version = C.sizeof(mem) | (2 << 24)
            check(lib.nvmlDeviceGetHandleByIndex_v2(i, C.byref(handle)))
            check(lib.nvmlDeviceGetUtilizationRates(handle, C.byref(util)))
            check(lib.nvmlDeviceGetMemoryInfo_v2(handle, C.byref(mem)))
            pids = process_ids(lib.nvmlDeviceGetComputeRunningProcesses_v3, handle)
            pids |= process_ids(lib.nvmlDeviceGetGraphicsRunningProcesses_v3, handle)
            owners = set()
            card_processes = []
            for pid in sorted(pids):
                proc = Path("/proc") / str(pid)
                if pid not in processes:
                    processes[pid] = dict(name=process_name(proc), user=process_owner(proc, names))
                process = processes[pid]
                card_processes.append(process)
                owners.add(process["user"] or "?")
            cards.append(dict(index=i, total=mem.total // 1048576, used=mem.used // 1048576, util=util.gpu,
                              pids=len(pids), users=", ".join(sorted(owners)), processes=card_processes))
        return cards
    finally:
        lib.nvmlShutdown()


def availability(cards, previous, candidates, now):
    next_candidates = {}
    for card in cards:
        i = card["index"]
        card["free_since"] = 0
        if card["pids"] == 0 and card["used"] <= 64 and card["util"] == 0:
            next_candidates[i] = candidates.get(i, now)
            if i in candidates:
                card["free_since"] = previous.get(i, 0) or candidates[i]
    return next_candidates


def mounts():
    items = {}
    for line in Path("/proc/self/mountinfo").read_text().splitlines():
        left, right = line.split(" - ", 1)
        kind, source = right.split()[:2]
        if kind not in {"nfs", "nfs4", "cifs", "smb3", "zfs", "ceph", "lustre"} and not source.startswith("/dev/"):
            continue
        if kind in {"squashfs", "iso9660", "tmpfs", "devtmpfs"}:
            continue
        path = re.sub(r"\\([0-7]{3})", lambda m: chr(int(m[1], 8)), left.split()[4])
        items[path] = kind
    if not items:
        raise ValueError("No storage mounts found")
    return sorted(items.items())


def measure(item):
    mount, kind = item
    row = dict(mount=mount, kind=kind)
    try:
        # An unreachable hard-mounted NFS share can keep df inside the kernel after SIGKILL.
        # Let that child keep its per-mount lock until it exits; other disks can still report.
        key = hashlib.sha256(os.fsencode(mount)).hexdigest()[:24]
        report = subprocess.Popen(["/usr/bin/flock", "-n", "-F", str(STATE / ("mount-" + key + ".lock")),
                                   "/usr/bin/df", "-B1", "--output=size,used,avail,pcent", "--", mount],
                                  stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True, env=dict(os.environ, LC_ALL="C"))
        try:
            output, error = report.communicate(timeout=8)
        except subprocess.TimeoutExpired:
            report.kill()
            report.poll()
            raise OSError("Mount query timed out")
        finally:
            report.stdout.close()
            report.stderr.close()
        if report.returncode:
            raise OSError(error.strip() or "Mount query busy or unavailable")
        total, used, avail, percent = output.splitlines()[-1].split()
        row.update(total=int(total), used=int(used), avail=int(avail), percent=int(percent.strip("%")))
    except (OSError, ValueError, subprocess.TimeoutExpired) as exc:
        row["error"] = str(exc)[:160]
    return row



DISKS = STATE / "disks.json"

def publish(path, doc):
    import tempfile
    with tempfile.NamedTemporaryFile(mode="w", dir=STATE, delete=False) as tmp:
        json.dump(doc, tmp, separators=(",", ":"))
    os.replace(tmp.name, path)

def cached(path):
    try:
        return json.loads(path.read_text())
    except (OSError, ValueError):
        return None

def disk_now():
    with (STATE / "disk.lock").open("a") as lock:
        fcntl.flock(lock, fcntl.LOCK_EX)
        try:
            with concurrent.futures.ThreadPoolExecutor(max_workers=8) as pool:
                doc = dict(disks=list(pool.map(measure, mounts())))
        except Exception as exc:
            doc = dict(error=str(exc))
        doc["at"] = int(time.time())
        publish(DISKS, doc)
        return doc

def gpu_now():
    now = int(time.time())
    cards = probe()
    old = cached(SNAPSHOT) or {}
    confirmed = {c["index"]: c["free_since"] for c in old.get("cards", [])} if abs(now-old.get("at",0)) < intervals()["gpu"]*2+5 else {}
    for card in cards:
        empty = card["pids"] == 0 and card["util"] == 0 and card["used"] <= 64
        card["free_since"] = confirmed.get(card["index"], 0) if empty else 0
    return dict(at=now, cards=cards)

def spawn(mode):
    return subprocess.Popen([sys.executable, "-B", str(Path(__file__).resolve()), mode],
                            stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL,
                            stderr=subprocess.DEVNULL, start_new_session=True)

def monitor():
    with (STATE / "worker.lock").open("a") as lock:
        try:
            fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except BlockingIOError:
            return
        previous, candidates = {}, {}
        old = cached(SNAPSHOT) or {}
        if abs(time.time()-old.get("at",0)) < intervals()["gpu"]*2+5:
            previous = {c["index"]: c["free_since"] for c in old.get("cards", [])}
            candidates = {i:t for i,t in previous.items() if t}
        def sample_gpu():
            nonlocal previous, candidates
            now = int(time.time())
            try:
                result = subprocess.run([sys.executable, "-B", __file__, "probe"], capture_output=True,
                                        text=True, timeout=25, check=False)
                if result.returncode:
                    raise RuntimeError(result.stderr.strip().splitlines()[-1])
                cards = json.loads(result.stdout)
                candidates = availability(cards, previous, candidates, now)
                previous = {c["index"]: c["free_since"] for c in cards}
                doc = dict(cards=cards)
            except Exception as exc:
                candidates, previous, doc = {}, {}, dict(error=str(exc)[:240])
            publish(SNAPSHOT, dict(doc, at=now))

        inode = os.stat(__file__).st_ino
        jobs = {"gpu": sample_gpu, "disk": disk_now}
        started, pending = {}, {}
        with concurrent.futures.ThreadPoolExecutor(max_workers=2) as pool:
            while os.stat(__file__).st_ino == inode:
                periods = intervals()
                for kind, job in jobs.items():
                    now = time.monotonic()
                    if now-started.get(kind, -float("inf")) >= periods[kind] and (kind not in pending or pending[kind].done()):
                        pending[kind] = pool.submit(job)
                        started[kind] = now
                time.sleep(1)

def intervals():
    return cached(STATE / "intervals.json") or dict(gpu=30,disk=300)

def ensure_worker():
    with (STATE / "worker.lock").open("a") as lock:
        try:
            fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except BlockingIOError:
            return
    spawn("monitor")

if __name__ == "__main__":
    os.umask(0o077)
    STATE.mkdir(mode=0o700, exist_ok=True)
    mode = sys.argv[1]
    if mode == "monitor":
        monitor()
    elif mode == "probe":
        print(json.dumps(probe()))
    else:
        if len(sys.argv) == 4:
            gpu_interval, disk_interval = map(int, sys.argv[2:])
            if not (5 <= gpu_interval <= 86400 and 15 <= disk_interval <= 86400):
                raise ValueError("Invalid interval")
            desired = dict(gpu=gpu_interval, disk=disk_interval)
            if intervals() != desired:
                publish(STATE / "intervals.json", desired)
        ensure_worker()
        if mode in ("gpu", "repair"):
            gpu = gpu_now()
        else:
            gpu = cached(SNAPSHOT)
        disk = disk_now() if mode in ("disk","repair","disk-repair") else cached(DISKS)
        print(json.dumps(dict(gpu=gpu, disk=disk)))



