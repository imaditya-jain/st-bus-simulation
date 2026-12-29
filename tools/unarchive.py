#!/usr/bin/env python3
"""
Extract an archive (RAR 4/5, 7z, zip, tar ...) with the system's libarchive through ctypes - no unrar on this machine.
Every entry goes under the destination folder (paths that would leave it are skipped).

    python3 tools/unarchive.py <archive> <dest_dir>
"""
import ctypes
import ctypes.util
import os
import sys

lib = ctypes.CDLL(ctypes.util.find_library("archive") or "libarchive.so.13")
lib.archive_read_new.restype = ctypes.c_void_p
lib.archive_read_support_filter_all.argtypes = [ctypes.c_void_p]
lib.archive_read_support_format_all.argtypes = [ctypes.c_void_p]
lib.archive_read_open_filename.argtypes = [ctypes.c_void_p, ctypes.c_char_p, ctypes.c_size_t]
lib.archive_read_next_header.argtypes = [ctypes.c_void_p, ctypes.POINTER(ctypes.c_void_p)]
lib.archive_entry_pathname.argtypes = [ctypes.c_void_p]
lib.archive_entry_pathname.restype = ctypes.c_char_p
lib.archive_entry_filetype.argtypes = [ctypes.c_void_p]
lib.archive_entry_filetype.restype = ctypes.c_uint
lib.archive_read_data.argtypes = [ctypes.c_void_p, ctypes.c_void_p, ctypes.c_size_t]
lib.archive_read_data.restype = ctypes.c_ssize_t
lib.archive_read_data_skip.argtypes = [ctypes.c_void_p]
lib.archive_error_string.argtypes = [ctypes.c_void_p]
lib.archive_error_string.restype = ctypes.c_char_p
lib.archive_read_free.argtypes = [ctypes.c_void_p]

AE_IFREG = 0o100000


def extract(path, dest):
    dest = os.path.abspath(dest)
    a = lib.archive_read_new()
    lib.archive_read_support_filter_all(a)
    lib.archive_read_support_format_all(a)
    if lib.archive_read_open_filename(a, path.encode(), 1 << 16) != 0:
        raise SystemExit("open failed: " + (lib.archive_error_string(a) or b"?").decode())
    entry = ctypes.c_void_p()
    buf = ctypes.create_string_buffer(1 << 20)
    n = 0
    while True:
        r = lib.archive_read_next_header(a, ctypes.byref(entry))
        if r == 1:                                   # ARCHIVE_EOF
            break
        if r < -10:                                  # fatal
            raise SystemExit("read failed: " + (lib.archive_error_string(a) or b"?").decode())
        name = lib.archive_entry_pathname(entry).decode("utf-8", "replace").replace("\\", "/")
        out = os.path.normpath(os.path.join(dest, name))
        if not out.startswith(dest + os.sep) or (lib.archive_entry_filetype(entry) & 0o170000) != AE_IFREG:
            lib.archive_read_data_skip(a)
            continue
        os.makedirs(os.path.dirname(out), exist_ok=True)
        with open(out, "wb") as f:
            while True:
                k = lib.archive_read_data(a, buf, len(buf))
                if k < 0:
                    raise SystemExit(f"data failed in {name}: " + (lib.archive_error_string(a) or b"?").decode())
                if k == 0:
                    break
                f.write(buf.raw[:k])
        n += 1
        print(f"{os.path.getsize(out):>10} {name}")
    lib.archive_read_free(a)
    print(f"{n} files -> {dest}")


if __name__ == "__main__":
    extract(sys.argv[1], sys.argv[2])
