/* A disc goes on after its last file: the drive finds empty sectors there, and an image of the disc ends without them. BloodRayne 2 (PlayStation 2) reads its last archive in blocks larger than what is
   left, the core answers with an error, and the game waits for ever on "Loading...". For the core each .iso is LEAD bytes longer than it is, and those are zero. The file itself is only read, never
   changed. */
#define _WIN32_WINNT 0x0A00
#define COBJMACROS
#include <windows.h>
#include <d3d11_1.h>
#include <string.h>
#include "hud.h"
#define LEAD (64 * 2048)
#define FILES 16
static struct { HANDLE h; long long size; } open_[FILES]; static SRWLOCK lock = SRWLOCK_INIT;
static long long size_of(HANDLE h) { long long n = 0; int i; if (!h || h == INVALID_HANDLE_VALUE) return 0; AcquireSRWLockShared(&lock); for (i = 0; i < FILES; i++) if (open_[i].h == h) n = open_[i].size; ReleaseSRWLockShared(&lock); return n; }
static HANDLE WINAPI our_open(const wchar_t *name, DWORD access, DWORD share, SECURITY_ATTRIBUTES *sec, DWORD how, DWORD flags, HANDLE like)
{
  HANDLE h = CreateFileW(name, access, share, sec, how, flags, like); size_t n = name ? wcslen(name) : 0; LARGE_INTEGER z; int i; DWORD e = GetLastError();
  if (h != INVALID_HANDLE_VALUE && !(access & (GENERIC_WRITE | FILE_WRITE_DATA)) && n > 4 && !_wcsicmp(name + n - 4, L".iso") && GetFileSizeEx(h, &z) && z.QuadPart >= 16 << 20 && z.QuadPart % 2048 == 0)
  { AcquireSRWLockExclusive(&lock); for (i = 0; i < FILES; i++) if (!open_[i].h) { open_[i].h = h; open_[i].size = z.QuadPart; break; } ReleaseSRWLockExclusive(&lock); }
  SetLastError(e); return h;
}
static BOOL WINAPI our_close(HANDLE h) { int i; if (size_of(h)) { AcquireSRWLockExclusive(&lock); for (i = 0; i < FILES; i++) if (open_[i].h == h) open_[i].h = NULL; ReleaseSRWLockExclusive(&lock); } return CloseHandle(h); }
static BOOL WINAPI our_size(HANDLE h, LARGE_INTEGER *z) { BOOL ok = GetFileSizeEx(h, z); if (ok && size_of(h)) z->QuadPart += LEAD; return ok; }
static BOOL WINAPI our_facts(HANDLE h, BY_HANDLE_FILE_INFORMATION *f) { BOOL ok = GetFileInformationByHandle(h, f); long long n = ok ? size_of(h) : 0; if (n) { n += LEAD; f->nFileSizeHigh = (DWORD)(n >> 32); f->nFileSizeLow = (DWORD)n; } return ok; }
static BOOL WINAPI our_seek(HANDLE h, LARGE_INTEGER to, LARGE_INTEGER *at, DWORD from) { long long n = from == FILE_END ? size_of(h) : 0; if (n) { to.QuadPart += n + LEAD; from = FILE_BEGIN; } return SetFilePointerEx(h, to, at, from); }
static DWORD WINAPI our_seek32(HANDLE h, LONG to, LONG *high, DWORD from)
{
  long long n = from == FILE_END ? size_of(h) : 0; LARGE_INTEGER p, at; if (!n) return SetFilePointer(h, to, high, from); if (high) { p.HighPart = *high; p.LowPart = (DWORD)to; } else p.QuadPart = to;
  p.QuadPart += n + LEAD; if (!SetFilePointerEx(h, p, &at, FILE_BEGIN)) return INVALID_SET_FILE_POINTER; if (high) *high = at.HighPart; SetLastError(0); return at.LowPart;
}
static BOOL WINAPI our_read(HANDLE h, void *to, DWORD n, DWORD *got, OVERLAPPED *o)
{
  long long size = size_of(h), at; DWORD had = 0, want; LARGE_INTEGER p, no = { 0 };
  if (!size) return ReadFile(h, to, n, got, o); if (o) at = (long long)o->OffsetHigh << 32 | o->Offset; else { if (!SetFilePointerEx(h, no, &p, FILE_CURRENT)) return ReadFile(h, to, n, got, o); at = p.QuadPart; }
  if (at + n <= size || at >= size + LEAD) return ReadFile(h, to, n, got, o); want = (DWORD)min((long long)n, size + LEAD - at);
  if (at < size) { if (!ReadFile(h, to, n, o ? NULL : &had, o) && (!o || GetLastError() != ERROR_IO_PENDING)) return FALSE; if (o && !GetOverlappedResult(h, o, &had, TRUE)) return FALSE; }
  memset((char *)to + had, 0, want - had); if (o) { o->Internal = 0; o->InternalHigh = want; if (o->hEvent) SetEvent(o->hEvent); } else { p.QuadPart = at + want; SetFilePointerEx(h, p, NULL, FILE_BEGIN); } if (got) *got = want; return TRUE;
}
/* The core has the whole image in its memory instead of reading it piece by piece. Then a stretch of addresses is kept free that is LEAD longer, the image goes in the first part of it and empty memory behind. */
typedef void *(WINAPI *keep_t)(HANDLE, void *, SIZE_T, ULONG, ULONG, void *, ULONG); typedef void *(WINAPI *view_t)(HANDLE, HANDLE, void *, ULONG64, SIZE_T, ULONG, ULONG, void *, ULONG);
static keep_t keep; static view_t view; static struct { HANDLE map; long long size; char *at, *rest; } maps[FILES];
static DWORD WINAPI our_size32(HANDLE h, DWORD *high) { long long n = size_of(h); if (!n) return GetFileSize(h, high); n += LEAD; if (high) *high = (DWORD)(n >> 32); SetLastError(0); return (DWORD)n; }
static HANDLE WINAPI our_map(HANDLE h, SECURITY_ATTRIBUTES *sec, DWORD how, DWORD high, DWORD low, const wchar_t *name)
{
  HANDLE m = CreateFileMappingW(h, sec, how, high, low, name); long long n = size_of(h); int i; DWORD e = GetLastError();
  if (m && n && !high && !low) { AcquireSRWLockExclusive(&lock); for (i = 0; i < FILES; i++) if (!maps[i].size) { maps[i].map = m; maps[i].size = n; maps[i].at = NULL; break; } ReleaseSRWLockExclusive(&lock); } SetLastError(e); return m;
}
static void *WINAPI our_view(HANDLE m, DWORD how, DWORD high, DWORD low, SIZE_T n)
{
  int i; char *at; SIZE_T first; if (high || low || n) return MapViewOfFile(m, how, high, low, n); AcquireSRWLockShared(&lock); for (i = 0; i < FILES; i++) if (maps[i].size && maps[i].map == m && !maps[i].at) break; ReleaseSRWLockShared(&lock); if (i == FILES) return MapViewOfFile(m, how, high, low, n);
  first = (SIZE_T)(maps[i].size + 4095) & ~(SIZE_T)4095; at = keep(NULL, NULL, first + LEAD, MEM_RESERVE | MEM_RESERVE_PLACEHOLDER, PAGE_NOACCESS, NULL, 0); if (!at) return NULL;
  if (!VirtualFree(at, first, MEM_RELEASE | MEM_PRESERVE_PLACEHOLDER)) { VirtualFree(at, 0, MEM_RELEASE); return NULL; }
  if (!keep(NULL, at + first, LEAD, MEM_RESERVE | MEM_COMMIT | MEM_REPLACE_PLACEHOLDER, PAGE_READWRITE, NULL, 0)) { VirtualFree(at, 0, MEM_RELEASE); VirtualFree(at + first, 0, MEM_RELEASE); return NULL; }
  if (!view(m, NULL, at, 0, first, MEM_REPLACE_PLACEHOLDER, PAGE_READONLY, NULL, 0)) { DWORD e = GetLastError(); VirtualFree(at, 0, MEM_RELEASE); VirtualFree(at + first, 0, MEM_RELEASE); SetLastError(e); return NULL; }
  maps[i].at = at; maps[i].rest = at + first; return at;
}
static BOOL WINAPI our_unview(const void *p) { int i; for (i = 0; p && i < FILES; i++) if (maps[i].size && maps[i].at == p) { VirtualFree(maps[i].rest, 0, MEM_RELEASE); maps[i].at = NULL; maps[i].map = NULL; maps[i].size = 0; } return UnmapViewOfFile(p); }
static SIZE_T WINAPI our_query(const void *p, MEMORY_BASIC_INFORMATION *f, SIZE_T n) { SIZE_T r = VirtualQuery(p, f, n); int i; for (i = 0; r && p && i < FILES; i++) if (maps[i].size && maps[i].at == p) f->RegionSize = maps[i].rest - maps[i].at + LEAD; return r; }
/* Not before Windows 10 1803: then a disc stays as long as it is. */
int disc_can(void) { HMODULE b = GetModuleHandleW(L"kernelbase.dll"); keep = b ? (keep_t)(void *)GetProcAddress(b, "VirtualAlloc2") : NULL; view = b ? (view_t)(void *)GetProcAddress(b, "MapViewOfFile3") : NULL; return keep && view; }
const struct swapped disc_calls[] = { { "CreateFileW", (void *)our_open }, { "CloseHandle", (void *)our_close }, { "GetFileSizeEx", (void *)our_size }, { "GetFileInformationByHandle", (void *)our_facts }, { "SetFilePointer", (void *)our_seek32 }, { "SetFilePointerEx", (void *)our_seek }, { "ReadFile", (void *)our_read }, { "GetFileSize", (void *)our_size32 }, { "CreateFileMappingW", (void *)our_map }, { "MapViewOfFile", (void *)our_view }, { "VirtualQuery", (void *)our_query }, { "UnmapViewOfFile", (void *)our_unview }, { NULL, NULL } };
