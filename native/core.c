/* The side of Lounge that a libretro core talks to. It is written in C because some cores (Nintendo 64) run on a stack of their own, where no C# may run,
   and because the graphics card is shared with the core: Direct3D 11 for most, OpenGL for the Nintendo 64, whose picture is handed over to Direct3D. */
#define COBJMACROS
#define CINTERFACE
#define _WIN32_WINNT 0x0A00
#include <windows.h>
#include <d3d11_4.h>
#include <d3d12.h>
#include <dxgi1_2.h>
#include <d3dcompiler.h>
#include <GL/gl.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include "libretro.h"
#include "vk.h"
#include "hud.h"
#undef OUT
#define OUT __declspec(dllexport)
#define DROP(p) do { if (p) { IUnknown_Release((IUnknown *)(p)); (p) = NULL; } } while (0)

typedef void (*proc_t)(void);
typedef void (*say_fn)(int level, const char *s);
typedef int (*ask_fn)(unsigned what, void *data);                    /* the few questions Lounge answers itself; only ever on the usual stack */
struct shape { unsigned wide, high, most_wide, most_high; float aspect; };
struct av { struct shape shape; double fps, rate; };
struct hw { int type; void (*reset)(void); uintptr_t (*framebuffer)(void); proc_t (*proc)(const char *); bool depth, stencil, bottom_left; unsigned major, minor; bool cache; void (*destroy)(void); bool debug; };
struct hw_d3d { int type; unsigned version; void *handle; ID3D11Device *device; ID3D11DeviceContext *context; int level; pD3DCompile compile; };
struct variable { const char *key, *value; };
struct disc { bool (*eject)(bool); bool (*ejected)(void); unsigned (*index)(void); bool (*set)(unsigned); unsigned (*count)(void); bool (*replace)(unsigned, const void *); bool (*add)(void); bool (*initial)(unsigned, const char *); bool (*path)(unsigned, char *, size_t); bool (*label)(unsigned, char *, size_t); };
struct picture { const void *data; int wide, high, pitch, format, fresh, hard; void *view; int tex_wide, tex_high, flip; };
struct option { char *key, *value; struct option *next; };

static say_fn say; static ask_fn ask; static char sysdir[1024], savedir[1024], self[1024]; static struct option *options, *old; static volatile LONG updated;
static ULONG_PTR low, top; static DWORD home;
static struct av av; static int av_new; static struct picture pic; static unsigned char *soft; static size_t soft_size; static int format, least = 2;
static short *sound, *heard; static int sounds, sound_room, heard_room; static SRWLOCK ears = SRWLOCK_INIT; static unsigned short keys[4]; static short axes[4][4], pulls[4][2]; static volatile unsigned short buzz[4][2];
static struct retro_memory_map map; static struct disc disc; static struct hw hw; static int hw_on, fast;
static ID3DDeviceContextState *ours, *theirs; static ID3D11DeviceContext1 *ctx1; static ID3D11Device *dev; static ID3D11DeviceContext *ctx; static ID3D11Texture2D *tex, *stage; static ID3D11ShaderResourceView *view; static D3D11_TEXTURE2D_DESC texd; static struct hw_d3d face;

static void note(const char *f, ...) { char b[1024]; va_list a; va_start(a, f); vsnprintf(b, sizeof b, f, a); va_end(a); if (say) say(1, b); }
static void core_log(int level, const char *f, ...) { char b[2048]; int n; va_list a; if (level < least) return; va_start(a, f); n = vsnprintf(b, sizeof b, f, a); va_end(a); if (n < 0) return; b[sizeof b - 1] = 0; n = (int)strlen(b); while (n && (b[n - 1] == '\n' || b[n - 1] == '\r')) b[--n] = 0; if (say) say(level, b); }
/* Whether this runs on the thread that runs the game and on the stack Windows gave it. */
static int usual(void) { char c; return GetCurrentThreadId() == home && (ULONG_PTR)&c > low && (ULONG_PTR)&c < top; }

/* ---- Direct3D 11 */
/* Level 11.0 and nothing newer: the PS2 core knows no other and would draw nothing. */
static int card(void)
{
  static const D3D_FEATURE_LEVEL want[] = { D3D_FEATURE_LEVEL_11_0 }; D3D_FEATURE_LEVEL got; HRESULT r; if (dev) return 1;
  r = D3D11CreateDevice(NULL, D3D_DRIVER_TYPE_HARDWARE, NULL, D3D11_CREATE_DEVICE_BGRA_SUPPORT, want, 1, D3D11_SDK_VERSION, &dev, &got, &ctx); if (FAILED(r)) { note("Direct3D 11: 0x%08X", (unsigned)r); dev = NULL; ctx = NULL; return 0; }
  face.type = 3; face.version = 1; face.device = dev; face.context = hud_on(dev, ctx); face.device = hud_device(dev); face.level = got; face.compile = D3DCompile;
  { ID3D11Device1 *d1 = NULL; if (SUCCEEDED(ID3D11Device_QueryInterface(dev, &IID_ID3D11Device1, (void **)&d1)) && SUCCEEDED(ID3D11DeviceContext_QueryInterface(ctx, &IID_ID3D11DeviceContext1, (void **)&ctx1))) ID3D11Device1_CreateDeviceContextState(d1, 0, want, 1, D3D11_SDK_VERSION, &IID_ID3D11Device1, NULL, &ours); DROP(d1); } return 1;
}
/* The shaders the PS2 core kept from earlier (its cache: an index of 64 bytes each, and the code) are all made before the game starts. The driver then has them ready when a game first draws with one, also after a new driver threw its own copies away. */
struct warm { const BYTE *idx, *code; LONG n, room; volatile LONG next, good; ID3D11DeviceChild **kept; }; static struct warm warm;
static BYTE *whole(const wchar_t *base, const wchar_t *end, DWORD *size)
{
  wchar_t f[1024]; HANDLE h; LARGE_INTEGER l; BYTE *b = NULL; if (_snwprintf_s(f, 1024, _TRUNCATE, L"%s%s", base, end) < 0) return NULL;
  h = CreateFileW(f, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, NULL, OPEN_EXISTING, 0, NULL); if (h == INVALID_HANDLE_VALUE) return NULL;
  if (GetFileSizeEx(h, &l) && l.QuadPart > 4 && l.QuadPart < 1 << 28 && (b = malloc((size_t)l.QuadPart)) && (!ReadFile(h, b, (DWORD)l.QuadPart, size, NULL) || *size != (DWORD)l.QuadPart)) { free(b); b = NULL; } CloseHandle(h); return b;
}
static DWORD WINAPI warmer(void *none)
{
  LONG i; (void)none;
  while ((i = InterlockedIncrement(&warm.next) - 1) < warm.n)
  {
    unsigned v[3]; HRESULT r = E_FAIL; memcpy(v, warm.idx + 4 + (size_t)i * 64 + 52, 12); if (v[1] > (unsigned)warm.room || v[2] > (unsigned)warm.room - v[1]) continue;
    if (v[0] == 0) r = ID3D11Device_CreateVertexShader(dev, warm.code + v[1], v[2], NULL, (ID3D11VertexShader **)&warm.kept[i]); else if (v[0] == 1) r = ID3D11Device_CreatePixelShader(dev, warm.code + v[1], v[2], NULL, (ID3D11PixelShader **)&warm.kept[i]);
    if (SUCCEEDED(r)) InterlockedIncrement(&warm.good); else warm.kept[i] = NULL;
  } return 0;
}
static void cool(void) { LONG i; for (i = 0; i < warm.n; i++) DROP(warm.kept[i]); free(warm.kept); memset(&warm, 0, sizeof warm); }
OUT int co_warm(const wchar_t *base)
{
  DWORD a = 0, b = 0; BYTE *idx, *code = NULL; HANDLE t[6]; SYSTEM_INFO si; int n = 0, most; cool(); idx = whole(base, L".idx", &a); if (idx) code = whole(base, L".bin", &b);
  if (code && (a - 4) % 64 == 0 && a > 4 && card() && (warm.kept = calloc((a - 4) / 64, sizeof *warm.kept)))
  {
    warm.idx = idx; warm.code = code; warm.n = (LONG)((a - 4) / 64); warm.room = (LONG)b; GetSystemInfo(&si); most = (int)si.dwNumberOfProcessors / 2; if (most > 6) most = 6;
    while (n < most - 1 && (t[n] = CreateThread(NULL, 0, warmer, NULL, 0, NULL))) n++; warmer(NULL); if (n) WaitForMultipleObjects(n, t, TRUE, INFINITE); while (n) CloseHandle(t[--n]); warm.idx = warm.code = NULL;
  }
  free(idx); free(code); return warm.good;
}
static DXGI_FORMAT plain(DXGI_FORMAT f) { return f == DXGI_FORMAT_R8G8B8A8_UNORM_SRGB || f == DXGI_FORMAT_R8G8B8A8_TYPELESS ? DXGI_FORMAT_R8G8B8A8_UNORM : f == DXGI_FORMAT_B8G8R8A8_UNORM_SRGB || f == DXGI_FORMAT_B8G8R8A8_TYPELESS ? DXGI_FORMAT_B8G8R8A8_UNORM : f; }
static void forget(void) { DROP(view); DROP(tex); DROP(stage); memset(&texd, 0, sizeof texd); }
static int surface(unsigned w, unsigned h, DXGI_FORMAT f, UINT bind)
{
  HRESULT r; if (tex && texd.Width == w && texd.Height == h && texd.Format == f) return 1; forget();
  texd.Width = w; texd.Height = h; texd.MipLevels = texd.ArraySize = 1; texd.Format = f; texd.SampleDesc.Count = 1; texd.BindFlags = bind;
  r = ID3D11Device_CreateTexture2D(dev, &texd, NULL, &tex); if (SUCCEEDED(r)) r = ID3D11Device_CreateShaderResourceView(dev, (ID3D11Resource *)tex, NULL, &view); if (FAILED(r)) { note("Picture of %u x %u: 0x%08X", w, h, (unsigned)r); forget(); return 0; } return 1;
}
/* The core leaves its picture where a shader would read it. It is copied, because the core goes on drawing there. */
static void take_d3d(unsigned w, unsigned h)
{
  ID3D11ShaderResourceView *v = NULL; ID3D11Resource *res = NULL; ID3D11Texture2D *t = NULL; D3D11_TEXTURE2D_DESC d; D3D11_SHADER_RESOURCE_VIEW_DESC vd; D3D11_BOX box; UINT sub = 0;
  ID3D11DeviceContext_PSGetShaderResources(ctx, 0, 1, &v); if (!v) return; ID3D11ShaderResourceView_GetResource(v, &res); ID3D11ShaderResourceView_GetDesc(v, &vd);
  if (res && SUCCEEDED(ID3D11Resource_QueryInterface(res, &IID_ID3D11Texture2D, (void **)&t)))
  {
    ID3D11Texture2D_GetDesc(t, &d); if (w > d.Width) w = d.Width; if (h > d.Height) h = d.Height; if (vd.ViewDimension == D3D11_SRV_DIMENSION_TEXTURE2D) sub = vd.Texture2D.MostDetailedMip; else if (vd.ViewDimension == D3D11_SRV_DIMENSION_TEXTURE2DARRAY) sub = vd.Texture2DArray.MostDetailedMip + vd.Texture2DArray.FirstArraySlice * d.MipLevels;
    if (d.SampleDesc.Count == 1 && surface(w, h, plain(vd.Format), D3D11_BIND_SHADER_RESOURCE))
    {
      box.left = box.top = box.front = 0; box.right = w; box.bottom = h; box.back = 1; ID3D11DeviceContext_CopySubresourceRegion(ctx, (ID3D11Resource *)tex, 0, 0, 0, 0, res, sub, &box);
      pic.hard = 1; pic.view = view; pic.wide = (int)w; pic.high = (int)h; pic.tex_wide = (int)w; pic.tex_high = (int)h; pic.flip = 0; pic.fresh++;
    }
  }
  DROP(t); DROP(res); DROP(v);
}

/* ---- OpenGL, in a window nobody sees */
typedef HGLRC (WINAPI *make_t)(HDC, HGLRC, const int *); typedef HANDLE (WINAPI *dxopen_t)(void *); typedef BOOL (WINAPI *dxclose_t)(HANDLE); typedef HANDLE (WINAPI *dxreg_t)(HANDLE, void *, GLuint, GLenum, GLenum); typedef BOOL (WINAPI *dxunreg_t)(HANDLE, HANDLE); typedef BOOL (WINAPI *dxlock_t)(HANDLE, GLint, HANDLE *);
typedef void (APIENTRY *gen_t)(GLsizei, GLuint *); typedef void (APIENTRY *bind_t)(GLenum, GLuint); typedef void (APIENTRY *tex2_t)(GLenum, GLenum, GLenum, GLuint, GLint); typedef void (APIENTRY *store_t)(GLenum, GLenum, GLsizei, GLsizei); typedef void (APIENTRY *attach_t)(GLenum, GLenum, GLenum, GLuint); typedef GLenum (APIENTRY *check_t)(GLenum); typedef BOOL (WINAPI *swap_t)(int);
static HWND wnd; static HDC dc; static HGLRC rc; static HMODULE gl; static GLuint fbo, gltex, depth; static HANDLE bridge;
/* The core draws into a texture of its own, and what is finished is copied into one of three that Direct3D knows too. There are two ways to share them. With the older one (WGL_NV_DX_interop) OpenGL gives a
   texture back only when the card is done with all it was told, so that the processor waits for the card in every frame: a game that keeps both busy has no time for that. With the newer one (EXT_memory_object)
   Direct3D is told to begin at a number, and a thread that does nothing else waits for the card to finish with OpenGL and then gives that number. EXT_semaphore would have the card do this by itself, but AMD's
   driver holds a lock in glSignalSemaphoreEXT while it waits for the helpers of all contexts, and a helper of the core's context that needs the lock then never ends: now and then a game stood still for good. */
static struct shared { ID3D11Texture2D *tex; ID3D11ShaderResourceView *view; HANDLE link; GLuint name, mem; } three[3];
static int front, shares; static ID3D11Fence *fence; static ID3D12Device *dev12; static ID3D12Fence *gate; static HGLRC rc2; static HANDLE watcher, some; static struct { void *sync; unsigned long long n; } line[16]; static volatile LONG put, got, enough; static ID3D11DeviceContext4 *ctx4; static unsigned long long reached; static int drew_any;     /* shares: 0 not at all, 1 the older way, 2 the newer */
typedef void (APIENTRY *copy_t)(GLuint, GLenum, GLint, GLint, GLint, GLint, GLuint, GLenum, GLint, GLint, GLint, GLint, GLsizei, GLsizei, GLsizei); typedef void (APIENTRY *import_t)(GLuint, unsigned long long, GLenum, void *); typedef void *(APIENTRY *mark_t)(GLenum, GLbitfield); typedef GLenum (APIENTRY *await_t)(void *, GLbitfield, unsigned long long); typedef void (APIENTRY *unmark_t)(void *);
typedef void (APIENTRY *room_t)(GLenum, GLsizei, GLenum, GLsizei, GLsizei, GLuint, unsigned long long); typedef void (APIENTRY *own_t)(GLuint, GLenum, const GLint *);
static copy_t Copy; static gen_t GenMem, DelMem; static import_t Import; static mark_t Mark; static await_t Await; static unmark_t Unmark; static room_t Room; static own_t Own; static make_t Make; static int asked[16]; static unsigned gw, gh; static unsigned char *readback;
static gen_t GenFB, GenRB, DelFB, DelRB; static bind_t BindFB, BindRB; static tex2_t FBTex; static store_t Store; static attach_t FBRB; static check_t CheckFB; static dxopen_t DxOpen; static dxclose_t DxClose; static dxreg_t DxReg; static dxunreg_t DxUnreg; static dxlock_t DxLock, DxUnlock;
static proc_t find(const char *n) { proc_t p = (proc_t)wglGetProcAddress(n); if (p == NULL || p == (proc_t)1 || p == (proc_t)2 || p == (proc_t)3 || p == (proc_t)-1) p = (proc_t)GetProcAddress(gl, n); return p; }
static uintptr_t framebuffer(void) { return fbo; }
/* The thread that waits for the card. When OpenGL is lost there is nothing to wait for, and Direct3D must not stand still because of that. */
static DWORD WINAPI watch(void *x)
{
  HDC d = GetDC(wnd); wglMakeCurrent(d, rc2);
  for (;;)
  {
    LONG end = enough; while (got != put) { int i = got & 15; if (line[i].sync) { while (Await(line[i].sync, 0, 200000000) == 0x911B && !enough) ; Unmark(line[i].sync); } ID3D12Fence_Signal(gate, line[i].n); InterlockedIncrement(&got); }
    if (end) break; WaitForSingleObject(some, INFINITE);
  }
  wglMakeCurrent(NULL, NULL); ReleaseDC(wnd, d); return 0;
}
static int watch_begin(HANDLE f)
{
  typedef HRESULT (WINAPI *make12_t)(IUnknown *, D3D_FEATURE_LEVEL, REFIID, void **); static make12_t make12; IDXGIDevice *d = NULL; IDXGIAdapter *a = NULL; HMODULE m; HRESULT e;
  if (!make12 && (m = LoadLibraryW(L"d3d12.dll"))) make12 = (make12_t)(void *)GetProcAddress(m, "D3D12CreateDevice"); if (!make12 || !Mark || !Await || !Unmark || !Make) return 0;
  if (!dev12 && SUCCEEDED(ID3D11Device_QueryInterface(dev, &IID_IDXGIDevice, (void **)&d)) && SUCCEEDED(IDXGIDevice_GetAdapter(d, &a))) make12((IUnknown *)a, D3D_FEATURE_LEVEL_11_0, &IID_ID3D12Device, (void **)&dev12); DROP(a); DROP(d); if (!dev12) return 0;
  e = ID3D12Device_OpenSharedHandle(dev12, f, &IID_ID3D12Fence, (void **)&gate); if (FAILED(e)) { gate = NULL; return 0; } rc2 = Make(dc, rc, asked); if (!rc2) return 0;
  put = got = enough = 0; if (!some) some = CreateEventW(NULL, FALSE, FALSE, NULL); watcher = CreateThread(NULL, 0, watch, NULL, 0, NULL); return watcher != NULL;
}
static void watch_end(void)
{
  if (watcher) { InterlockedExchange(&enough, 1); SetEvent(some); WaitForSingleObject(watcher, INFINITE); CloseHandle(watcher); watcher = NULL; } if (rc2) wglDeleteContext(rc2); rc2 = NULL; DROP(gate);
}
static void three_gone(void)
{
  int i; watch_end(); for (i = 0; i < 3; i++) { struct shared *x = &three[i]; if (x->link) DxUnreg(bridge, x->link); if (x->name) glDeleteTextures(1, &x->name); if (x->mem) DelMem(1, &x->mem); DROP(x->view); DROP(x->tex); memset(x, 0, sizeof *x); }
  DROP(fence); DROP(ctx4); DROP(stage); reached = 0; front = shares = drew_any = 0;
}
/* how: 1 the older way, 2 the newer. What one driver or the other lacks shows here, and then the next best way is taken. */
static int three_make(unsigned w, unsigned h, int how)
{
  int i; GLint yes = 1; HRESULT e = S_OK; while (glGetError()) if (++yes > 100) return 0; yes = 1;
  memset(&texd, 0, sizeof texd); texd.Width = w; texd.Height = h; texd.MipLevels = texd.ArraySize = 1; texd.Format = DXGI_FORMAT_R8G8B8A8_UNORM; texd.SampleDesc.Count = 1; texd.BindFlags = D3D11_BIND_SHADER_RESOURCE | D3D11_BIND_RENDER_TARGET; if (how == 2) texd.MiscFlags = D3D11_RESOURCE_MISC_SHARED | D3D11_RESOURCE_MISC_SHARED_NTHANDLE;
  if (how == 2)
  {
    ID3D11Device5 *d5 = NULL; HANDLE f = NULL; if (!GenMem || !DelMem || !Import || !Room || !Own) return 0;
    if (SUCCEEDED(e = ID3D11Device_QueryInterface(dev, &IID_ID3D11Device5, (void **)&d5)) && SUCCEEDED(e = ID3D11DeviceContext_QueryInterface(ctx, &IID_ID3D11DeviceContext4, (void **)&ctx4)) && SUCCEEDED(e = ID3D11Device5_CreateFence(d5, 0, D3D11_FENCE_FLAG_SHARED, &IID_ID3D11Fence, (void **)&fence))) e = ID3D11Fence_CreateSharedHandle(fence, NULL, GENERIC_ALL, NULL, &f);
    DROP(d5); if (SUCCEEDED(e) && !watch_begin(f)) e = E_FAIL; if (f) CloseHandle(f); if (FAILED(e) || glGetError()) { three_gone(); return 0; }
  }
  for (i = 0; i < 3; i++)
  {
    struct shared *x = &three[i]; if (FAILED(ID3D11Device_CreateTexture2D(dev, &texd, NULL, &x->tex)) || FAILED(ID3D11Device_CreateShaderResourceView(dev, (ID3D11Resource *)x->tex, NULL, &x->view))) { three_gone(); return 0; }
    glGenTextures(1, &x->name); if (how == 1) { if (!bridge) bridge = DxOpen(dev); if (bridge) x->link = DxReg(bridge, x->tex, x->name, GL_TEXTURE_2D, 0); if (!x->link) { three_gone(); return 0; } }
    else
    {
      IDXGIResource1 *res = NULL; HANDLE m = NULL; if (SUCCEEDED(e = ID3D11Texture2D_QueryInterface(x->tex, &IID_IDXGIResource1, (void **)&res))) e = IDXGIResource1_CreateSharedHandle(res, NULL, DXGI_SHARED_RESOURCE_READ | DXGI_SHARED_RESOURCE_WRITE, NULL, &m); DROP(res); if (FAILED(e)) { three_gone(); return 0; }
      GenMem(1, &x->mem); Own(x->mem, 0x9581, &yes); Import(x->mem, (unsigned long long)w * h * 8, 0x958B, m); glBindTexture(GL_TEXTURE_2D, x->name); Room(GL_TEXTURE_2D, 1, GL_RGBA8, w, h, x->mem, 0); glBindTexture(GL_TEXTURE_2D, 0); glFinish(); CloseHandle(m); if (glGetError()) { three_gone(); return 0; }      /* the driver does all this later, and AMD's crashes when the handle is gone by then */
    }
  }
  shares = how; return 1;
}
/* After a frame: on with the picture to Direct3D, if there is one. */
static void gl_done(void)
{
  struct shared *x; int n = (front + 1) % 3; if (!drew_any || !shares) { glFlush(); return; } drew_any = 0; x = &three[n]; if (shares == 1 && !DxLock(bridge, 1, &x->link)) { glFlush(); return; }
  Copy(gltex, GL_TEXTURE_2D, 0, 0, 0, 0, x->name, GL_TEXTURE_2D, 0, 0, 0, 0, gw, gh, 1);
  if (shares == 1) { glFlush(); DxUnlock(bridge, 1, &x->link); }
  else { void *s = Mark(0x9117, 0); glFlush(); while (put - got >= 15) Sleep(1); line[put & 15].sync = s; line[put & 15].n = ++reached; InterlockedIncrement(&put); SetEvent(some); ID3D11DeviceContext4_Wait(ctx4, fence, reached); }
  front = n; pic.view = x->view; pic.fresh++;
}
static void gl_close(void)
{
  if (rc) { wglMakeCurrent(dc, rc); three_gone(); if (bridge) DxClose(bridge); if (fbo) DelFB(1, &fbo); if (depth) DelRB(1, &depth); if (gltex) glDeleteTextures(1, &gltex); wglMakeCurrent(NULL, NULL); wglDeleteContext(rc); } DROP(dev12);
  if (wnd) { if (dc) ReleaseDC(wnd, dc); DestroyWindow(wnd); } free(readback); readback = NULL; wnd = NULL; dc = NULL; rc = NULL; bridge = NULL; fbo = gltex = depth = 0; gw = gh = 0;
}
static int gl_open(void)
{
  PIXELFORMATDESCRIPTOR p = { sizeof p, 1, PFD_DRAW_TO_WINDOW | PFD_SUPPORT_OPENGL | PFD_DOUBLEBUFFER, PFD_TYPE_RGBA, 32 }; HGLRC first; make_t make; swap_t swap; int a[16], n = 0;
  gl = GetModuleHandleW(L"opengl32.dll"); wnd = CreateWindowExW(0, L"static", L"", WS_POPUP, 0, 0, 8, 8, NULL, NULL, NULL, NULL); if (!wnd) return 0; dc = GetDC(wnd); if (!SetPixelFormat(dc, ChoosePixelFormat(dc, &p), &p)) { gl_close(); return 0; }
  first = wglCreateContext(dc); if (!first) { gl_close(); return 0; } wglMakeCurrent(dc, first); make = Make = (make_t)wglGetProcAddress("wglCreateContextAttribsARB"); memset(asked, 0, sizeof asked);
  if (make && hw.type == 3) { a[n++] = 0x2091; a[n++] = hw.major ? hw.major : 3; a[n++] = 0x2092; a[n++] = hw.major ? hw.minor : 3; a[n++] = 0x9126; a[n++] = 1; a[n] = 0; memcpy(asked, a, (n + 1) * sizeof *a); rc = make(dc, NULL, a); }
  if (rc) { wglMakeCurrent(dc, rc); wglDeleteContext(first); } else if (hw.type == 3) { note("OpenGL %u.%u is not there", hw.major, hw.minor); wglMakeCurrent(NULL, NULL); wglDeleteContext(first); gl_close(); return 0; } else rc = first;
#define G(v, t, n) v = (t)find(n)
  G(GenFB, gen_t, "glGenFramebuffers"); G(DelFB, gen_t, "glDeleteFramebuffers"); G(BindFB, bind_t, "glBindFramebuffer"); G(FBTex, tex2_t, "glFramebufferTexture2D"); G(GenRB, gen_t, "glGenRenderbuffers"); G(DelRB, gen_t, "glDeleteRenderbuffers"); G(BindRB, bind_t, "glBindRenderbuffer"); G(Store, store_t, "glRenderbufferStorage"); G(FBRB, attach_t, "glFramebufferRenderbuffer"); G(CheckFB, check_t, "glCheckFramebufferStatus");
  G(DxOpen, dxopen_t, "wglDXOpenDeviceNV"); G(DxClose, dxclose_t, "wglDXCloseDeviceNV"); G(DxReg, dxreg_t, "wglDXRegisterObjectNV"); G(DxUnreg, dxunreg_t, "wglDXUnregisterObjectNV"); G(DxLock, dxlock_t, "wglDXLockObjectsNV"); G(DxUnlock, dxlock_t, "wglDXUnlockObjectsNV"); G(swap, swap_t, "wglSwapIntervalEXT"); if (swap) swap(0);
  G(Copy, copy_t, "glCopyImageSubData"); G(GenMem, gen_t, "glCreateMemoryObjectsEXT"); G(DelMem, gen_t, "glDeleteMemoryObjectsEXT"); G(Import, import_t, "glImportMemoryWin32HandleEXT"); G(Own, own_t, "glMemoryObjectParameterivEXT"); G(Room, room_t, "glTexStorageMem2DEXT"); G(Mark, mark_t, "glFenceSync"); G(Await, await_t, "glClientWaitSync"); G(Unmark, unmark_t, "glDeleteSync");
  if (!GenFB || !GenRB || !BindFB || !BindRB || !FBTex || !Store || !FBRB || !CheckFB || !DelFB || !DelRB) { gl_close(); return 0; } return 1;
}
/* The Xbox core built for Lounge asks here for what is newer than OpenGL 1.1, and has the rest from Windows. */
static proc_t find_hud(const char *n) { return (proc_t)hud_named(n, (void *)find(n)); }
/* A core may switch to a context of its own and leave it at that. */
static void gl_mine(void) { if (rc && wglGetCurrentContext() != rc) wglMakeCurrent(dc, rc); }
/* The core draws into this. Its number stays the same when the size changes. */
static int gl_size(unsigned w, unsigned h)
{
  if (w == gw && h == gh && fbo) return 1; three_gone(); if (gltex) glDeleteTextures(1, &gltex); if (depth) DelRB(1, &depth); if (!fbo) GenFB(1, &fbo); forget(); glGenTextures(1, &gltex); GenRB(1, &depth); gw = w; gh = h;
  if (card() && Copy) { int first = getenv("LOUNGE_SHARE") ? atoi(getenv("LOUNGE_SHARE")) : hud_own() ? 2 : 1;       /* only the Xbox core built for Lounge has been tried at length with the newer way */ hud_card(dev); if ((first < 2 || !three_make(w, h, 2)) && first && DxOpen && DxReg && DxLock && DxUnlock && DxUnreg) three_make(w, h, 1); }
  if (card() && !bridge && DxOpen) bridge = DxOpen(dev);       /* larger textures come that way */
  glBindTexture(GL_TEXTURE_2D, gltex); glTexImage2D(GL_TEXTURE_2D, 0, GL_RGBA8, w, h, 0, GL_RGBA, GL_UNSIGNED_BYTE, NULL); glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, GL_LINEAR); glTexParameteri(GL_TEXTURE_2D, 0x813D, 0); glBindTexture(GL_TEXTURE_2D, 0);
  if (pic.hard) { pic.view = three[front].view; pic.hard = shares != 0; pic.fresh++; }        /* what it pointed at is gone */
  note(shares == 2 ? "OpenGL: the card hands the picture over" : shares ? "OpenGL: the picture is handed over the older way" : "OpenGL: the picture goes the long way"); if (!shares) { free(readback); readback = (unsigned char *)malloc((size_t)w * h * 4); }
  BindRB(0x8D41, depth); Store(0x8D41, 0x88F0, w, h); BindRB(0x8D41, 0); BindFB(0x8D40, fbo); FBTex(0x8D40, 0x8CE0, GL_TEXTURE_2D, gltex, 0); FBRB(0x8D40, 0x821A, 0x8D41, depth); if (CheckFB(0x8D40) != 0x8CD5) { note("OpenGL: no picture of %u x %u", w, h); return 0; } glClearColor(0, 0, 0, 1); glClear(GL_COLOR_BUFFER_BIT); return 1;
}
/* A larger texture made with Direct3D becomes one of OpenGL, without a way through the memory of the computer. */
GLuint gl_keep(ID3D11Resource *r, int w, int h)
{
  typedef void (APIENTRY *copy_t)(GLuint, GLenum, GLint, GLint, GLint, GLint, GLuint, GLenum, GLint, GLint, GLint, GLint, GLsizei, GLsizei, GLsizei); static copy_t copy; GLuint t[2]; HANDLE a; int done = 0; if (!bridge) return 0; gl_mine(); if (!copy) copy = (copy_t)find("glCopyImageSubData"); if (!copy) return 0;
  glGenTextures(2, t); a = DxReg(bridge, r, t[0], GL_TEXTURE_2D, 0);
  if (a) { if (DxLock(bridge, 1, &a)) { glBindTexture(GL_TEXTURE_2D, t[1]); glTexParameteri(GL_TEXTURE_2D, 0x813D, 0); glTexImage2D(GL_TEXTURE_2D, 0, GL_RGBA8, w, h, 0, GL_RGBA, GL_UNSIGNED_BYTE, NULL); glBindTexture(GL_TEXTURE_2D, 0); copy(t[0], GL_TEXTURE_2D, 0, 0, 0, 0, t[1], GL_TEXTURE_2D, 0, 0, 0, 0, w, h, 1); glFlush(); DxUnlock(bridge, 1, &a); done = 1; } DxUnreg(bridge, a); }
  glDeleteTextures(done ? 1 : 2, t); if (!done) { note("OpenGL: a larger texture did not come over"); return 0; } return t[1];
}

/* ---- Direct3D 12, for the exact renderer of the PS2 core. The core gets a device and a queue on the same card, and each finished picture is copied there into one of the three textures that Direct3D 11 knows too.
   Direct3D 11 waits on the card for the copy, never the processor. */
struct hw_d3d12 { int type; unsigned version; void *handle; ID3D12Device *device; ID3D12CommandQueue *queue; pD3DCompile compile; D3D12_RESOURCE_STATES state; void (*set)(void *, ID3D12Resource *, DXGI_FORMAT); };
static struct hw_d3d12 face12; static ID3D12CommandQueue *queue12; static ID3D12GraphicsCommandList *list12; static ID3D12Resource *given; static DXGI_FORMAT given_as; static struct { ID3D12CommandAllocator *room; ID3D12Resource *tex; unsigned long long n; } way[3]; static HANDLE idle12;
static void d12_wait(unsigned long long n) { if (gate && n && ID3D12Fence_GetCompletedValue(gate) < n && SUCCEEDED(ID3D12Fence_SetEventOnCompletion(gate, n, idle12))) WaitForSingleObject(idle12, 2000); }
static void d12_idle(void) { if (!queue12 || !gate) return; if (SUCCEEDED(ID3D12CommandQueue_Signal(queue12, gate, ++reached))) d12_wait(reached); }
static void d12_forget(void) { int i; d12_idle(); for (i = 0; i < 3; i++) { DROP(way[i].tex); DROP(three[i].view); DROP(three[i].tex); } DROP(stage); shares = front = 0; memset(&texd, 0, sizeof texd); pic.view = NULL; pic.hard = 0; }
static void d12_close(void) { int i; d12_forget(); for (i = 0; i < 3; i++) { DROP(way[i].room); way[i].n = 0; } DROP(list12); DROP(given); DROP(gate); DROP(fence); DROP(ctx4); DROP(queue12); DROP(dev12); if (idle12) CloseHandle(idle12); idle12 = NULL; reached = 0; }
static void d12_given(void *h, ID3D12Resource *r, DXGI_FORMAT f) { (void)h; if (r) ID3D12Resource_AddRef(r); DROP(given); given = r; given_as = f; }
static int d12_open(void)
{
  typedef HRESULT (WINAPI *make12_t)(IUnknown *, D3D_FEATURE_LEVEL, REFIID, void **); HMODULE m = LoadLibraryW(L"d3d12.dll"); make12_t make = m ? (make12_t)(void *)GetProcAddress(m, "D3D12CreateDevice") : NULL;
  IDXGIDevice *d = NULL; IDXGIAdapter *a = NULL; ID3D11Device5 *d5 = NULL; HANDLE f = NULL; D3D12_COMMAND_QUEUE_DESC q; int i; HRESULT e = E_NOINTERFACE; if (!make || !card()) return 0; memset(&q, 0, sizeof q);
  if (SUCCEEDED(e = ID3D11Device_QueryInterface(dev, &IID_IDXGIDevice, (void **)&d)) && SUCCEEDED(e = IDXGIDevice_GetAdapter(d, &a))) e = make((IUnknown *)a, D3D_FEATURE_LEVEL_11_0, &IID_ID3D12Device, (void **)&dev12); DROP(a); DROP(d);
  if (SUCCEEDED(e)) e = ID3D12Device_CreateCommandQueue(dev12, &q, &IID_ID3D12CommandQueue, (void **)&queue12);
  for (i = 0; i < 3 && SUCCEEDED(e); i++) e = ID3D12Device_CreateCommandAllocator(dev12, D3D12_COMMAND_LIST_TYPE_DIRECT, &IID_ID3D12CommandAllocator, (void **)&way[i].room);
  if (SUCCEEDED(e)) e = ID3D12Device_CreateCommandList(dev12, 0, D3D12_COMMAND_LIST_TYPE_DIRECT, way[0].room, NULL, &IID_ID3D12GraphicsCommandList, (void **)&list12); if (SUCCEEDED(e)) e = ID3D12GraphicsCommandList_Close(list12);
  if (SUCCEEDED(e) && SUCCEEDED(e = ID3D11Device_QueryInterface(dev, &IID_ID3D11Device5, (void **)&d5)) && SUCCEEDED(e = ID3D11DeviceContext_QueryInterface(ctx, &IID_ID3D11DeviceContext4, (void **)&ctx4)) && SUCCEEDED(e = ID3D11Device5_CreateFence(d5, 0, D3D11_FENCE_FLAG_SHARED, &IID_ID3D11Fence, (void **)&fence)) && SUCCEEDED(e = ID3D11Fence_CreateSharedHandle(fence, NULL, GENERIC_ALL, NULL, &f))) e = ID3D12Device_OpenSharedHandle(dev12, f, &IID_ID3D12Fence, (void **)&gate);
  DROP(d5); if (f) CloseHandle(f); idle12 = CreateEventW(NULL, FALSE, FALSE, NULL); if (FAILED(e)) { note("Direct3D 12: 0x%08X", (unsigned)e); d12_close(); return 0; }
  face12.type = 4; face12.version = 1; face12.handle = &face12; face12.device = dev12; face12.queue = queue12; face12.compile = D3DCompile; face12.state = D3D12_RESOURCE_STATE_PIXEL_SHADER_RESOURCE; face12.set = d12_given; note("Direct3D 12 for the core"); return 1;
}
/* Whether this card can do what the exact renderer asks for. Without it the core would not start a game. */
OUT int co_exact(void)
{
  typedef HRESULT (WINAPI *make12_t)(IUnknown *, D3D_FEATURE_LEVEL, REFIID, void **); HMODULE m = LoadLibraryW(L"d3d12.dll"); make12_t make = m ? (make12_t)(void *)GetProcAddress(m, "D3D12CreateDevice") : NULL; ID3D12Device *d = NULL; ID3D11Device *e = NULL; ID3D11Device5 *e5 = NULL; IDXGIDevice *x = NULL; IDXGIAdapter *a = NULL;
  D3D12_FEATURE_DATA_D3D12_OPTIONS o; D3D12_FEATURE_DATA_D3D12_OPTIONS1 o1; D3D12_FEATURE_DATA_SHADER_MODEL s; int yes = 0; memset(&o, 0, sizeof o); memset(&o1, 0, sizeof o1); s.HighestShaderModel = (D3D_SHADER_MODEL)0x60;
  if (make && SUCCEEDED(D3D11CreateDevice(NULL, D3D_DRIVER_TYPE_HARDWARE, NULL, 0, NULL, 0, D3D11_SDK_VERSION, &e, NULL, NULL)) && SUCCEEDED(ID3D11Device_QueryInterface(e, &IID_ID3D11Device5, (void **)&e5)) && SUCCEEDED(ID3D11Device_QueryInterface(e, &IID_IDXGIDevice, (void **)&x)) && SUCCEEDED(IDXGIDevice_GetAdapter(x, &a)) && SUCCEEDED(make((IUnknown *)a, D3D_FEATURE_LEVEL_11_0, &IID_ID3D12Device, (void **)&d)))
    yes = SUCCEEDED(ID3D12Device_CheckFeatureSupport(d, D3D12_FEATURE_D3D12_OPTIONS, &o, sizeof o)) && SUCCEEDED(ID3D12Device_CheckFeatureSupport(d, D3D12_FEATURE_D3D12_OPTIONS1, &o1, sizeof o1)) && SUCCEEDED(ID3D12Device_CheckFeatureSupport(d, D3D12_FEATURE_SHADER_MODEL, &s, sizeof s)) && o.ResourceBindingTier >= D3D12_RESOURCE_BINDING_TIER_2 && s.HighestShaderModel >= 0x60 && o1.WaveOps && o1.Int64ShaderOps && o1.WaveLaneCountMin;
  DROP(d); DROP(a); DROP(x); DROP(e5); DROP(e); return yes;
}
static int d12_size(unsigned w, unsigned h, DXGI_FORMAT f)
{
  int i; HRESULT e = S_OK; if (shares && texd.Width == w && texd.Height == h && texd.Format == f) return 1; d12_forget();
  texd.Width = w; texd.Height = h; texd.MipLevels = texd.ArraySize = 1; texd.Format = f; texd.SampleDesc.Count = 1; texd.BindFlags = D3D11_BIND_SHADER_RESOURCE | D3D11_BIND_RENDER_TARGET; texd.MiscFlags = D3D11_RESOURCE_MISC_SHARED | D3D11_RESOURCE_MISC_SHARED_NTHANDLE;
  for (i = 0; i < 3 && SUCCEEDED(e); i++)
  {
    IDXGIResource1 *r = NULL; HANDLE m = NULL; if (SUCCEEDED(e = ID3D11Device_CreateTexture2D(dev, &texd, NULL, &three[i].tex)) && SUCCEEDED(e = ID3D11Device_CreateShaderResourceView(dev, (ID3D11Resource *)three[i].tex, NULL, &three[i].view)) && SUCCEEDED(e = ID3D11Texture2D_QueryInterface(three[i].tex, &IID_IDXGIResource1, (void **)&r))
      && SUCCEEDED(e = IDXGIResource1_CreateSharedHandle(r, NULL, DXGI_SHARED_RESOURCE_READ | DXGI_SHARED_RESOURCE_WRITE, NULL, &m))) e = ID3D12Device_OpenSharedHandle(dev12, m, &IID_ID3D12Resource, (void **)&way[i].tex); DROP(r); if (m) CloseHandle(m);
  }
  if (FAILED(e)) { note("Direct3D 12: no picture of %u x %u, format %d: 0x%08X", w, h, (int)f, (unsigned)e); d12_forget(); return 0; } ID3D11DeviceContext_Flush(ctx); shares = 3; note("Direct3D 12: pictures of %u x %u, format %d", w, h, (int)f); return 1;
}
static void take_d12(unsigned w, unsigned h)
{
  D3D12_RESOURCE_DESC d; D3D12_RESOURCE_BARRIER b; D3D12_TEXTURE_COPY_LOCATION from, to; D3D12_BOX box; ID3D12CommandList *go; int n; if (!given || !queue12) return;
#undef ID3D12Resource_GetDesc
  given->lpVtbl->GetDesc(given, &d); if (w > d.Width) w = (unsigned)d.Width; if (h > d.Height) h = d.Height; if (d.SampleDesc.Count != 1 || !d12_size(w, h, plain(given_as))) return; n = (front + 1) % 3; d12_wait(way[n].n);
  if (FAILED(ID3D12CommandAllocator_Reset(way[n].room)) || FAILED(ID3D12GraphicsCommandList_Reset(list12, way[n].room, NULL))) return; memset(&b, 0, sizeof b); memset(&from, 0, sizeof from); memset(&to, 0, sizeof to);
  b.Transition.pResource = given; b.Transition.StateBefore = face12.state; b.Transition.StateAfter = D3D12_RESOURCE_STATE_COPY_SOURCE; ID3D12GraphicsCommandList_ResourceBarrier(list12, 1, &b);
  from.pResource = given; to.pResource = way[n].tex; box.left = box.top = box.front = 0; box.right = w; box.bottom = h; box.back = 1; ID3D12GraphicsCommandList_CopyTextureRegion(list12, &to, 0, 0, 0, &from, &box);
  b.Transition.StateBefore = D3D12_RESOURCE_STATE_COPY_SOURCE; b.Transition.StateAfter = face12.state; ID3D12GraphicsCommandList_ResourceBarrier(list12, 1, &b); if (FAILED(ID3D12GraphicsCommandList_Close(list12))) return;
  go = (ID3D12CommandList *)list12; ID3D12CommandQueue_ExecuteCommandLists(queue12, 1, &go); way[n].n = ++reached; ID3D12CommandQueue_Signal(queue12, gate, reached); ID3D11DeviceContext4_Wait(ctx4, fence, reached);
  front = n; pic.hard = 1; pic.view = three[n].view; pic.wide = pic.tex_wide = (int)w; pic.high = pic.tex_high = (int)h; pic.flip = 0; pic.fresh++;
}
/* ---- Vulkan, for the exact renderer of the PS2 core where the card has it: a game that sends the card thousands of small jobs for one picture costs the processor much less there than with Direct3D 12.
   The core makes its device through Lounge, and each finished picture is copied into one of the three textures that Direct3D 11 knows too. The card itself keeps the two in step, by a fence that both know. */
#define VKF(X) X(DestroyInstance) X(EnumeratePhysicalDevices) X(GetPhysicalDeviceProperties2) X(EnumerateDeviceExtensionProperties) X(CreateDevice) X(GetDeviceProcAddr) X(GetPhysicalDeviceMemoryProperties)
#define VKD(X) X(DestroyDevice) X(DeviceWaitIdle) X(CreateCommandPool) X(DestroyCommandPool) X(AllocateCommandBuffers) X(BeginCommandBuffer) X(EndCommandBuffer) X(CmdPipelineBarrier) X(CmdCopyImage) X(QueueSubmit) X(CreateFence) X(DestroyFence) X(WaitForFences) X(ResetFences) \
  X(CreateSemaphore) X(DestroySemaphore) X(ImportSemaphoreWin32HandleKHR) X(CreateImage) X(DestroyImage) X(AllocateMemory) X(FreeMemory) X(BindImageMemory) X(GetImageMemoryRequirements) X(GetMemoryWin32HandlePropertiesKHR)
#define VKP(n) static PFN_vk##n v##n;
VKF(VKP) VKD(VKP)
#undef VKP
static struct retro_hw_render_interface_vulkan facevk; static struct retro_hw_render_context_negotiation_interface_vulkan talk; static int talks; static PFN_vkGetInstanceProcAddr vkfind; static PFN_vkCreateInstance vkmake; static VkInstance vki; static VkPhysicalDevice vkg; static VkDevice vkd; static VkQueue vkq; static uint32_t vkf;
static VkCommandPool vkpool; static VkSemaphore vksem; static struct { VkCommandBuffer cmd; VkFence done; int used; VkImage img; VkDeviceMemory mem; } vkw[3]; static int vkat; static const struct retro_vulkan_image *vkgiven; static CRITICAL_SECTION vklock; static int vklocks; static volatile LONG vklost;
static void vk_lock(void *h) { (void)h; EnterCriticalSection(&vklock); } static void vk_unlock(void *h) { (void)h; LeaveCriticalSection(&vklock); }
static void vk_wait(int n) { if (vkw[n].used && vWaitForFences(vkd, 1, &vkw[n].done, VK_TRUE, 2000000000ull) == VK_ERROR_DEVICE_LOST) vklost = 1; }
static void vk_forget(void)
{
  int i; if (!vkd) return; for (i = 0; i < 3; i++) { vk_wait(i); if (vkw[i].img) vDestroyImage(vkd, vkw[i].img, NULL); if (vkw[i].mem) vFreeMemory(vkd, vkw[i].mem, NULL); vkw[i].img = VK_NULL_HANDLE; vkw[i].mem = VK_NULL_HANDLE; DROP(three[i].view); DROP(three[i].tex); }
  DROP(stage); shares = front = 0; memset(&texd, 0, sizeof texd); pic.view = NULL; pic.hard = 0;
}
static void vk_close(void)
{
  int i; if (vkd) { vk_lock(NULL); vDeviceWaitIdle(vkd); vk_unlock(NULL); vk_forget(); for (i = 0; i < 3; i++) if (vkw[i].done) vDestroyFence(vkd, vkw[i].done, NULL); if (vksem) vDestroySemaphore(vkd, vksem, NULL); if (vkpool) vDestroyCommandPool(vkd, vkpool, NULL); vDestroyDevice(vkd, NULL); }
  if (vki) vDestroyInstance(vki, NULL); memset(vkw, 0, sizeof vkw); vksem = VK_NULL_HANDLE; vkpool = VK_NULL_HANDLE; vkd = NULL; vki = NULL; vkg = NULL; vkgiven = NULL; vkat = 0; vklost = 0; talks = 0; DROP(fence); DROP(ctx4); reached = 0;
}
/* The card that Direct3D draws with, if Vulkan knows it and can share with Direct3D. */
static VkPhysicalDevice vk_same(VkInstance in)
{
  VkPhysicalDevice all[16], got = VK_NULL_HANDLE; uint32_t n = 16, i, k, m; IDXGIDevice *d = NULL; IDXGIAdapter *a = NULL; DXGI_ADAPTER_DESC s; int ok = 0;
  if (SUCCEEDED(ID3D11Device_QueryInterface(dev, &IID_IDXGIDevice, (void **)&d)) && SUCCEEDED(IDXGIDevice_GetAdapter(d, &a)) && SUCCEEDED(IDXGIAdapter_GetDesc(a, &s))) ok = 1; DROP(a); DROP(d); if (!ok || vEnumeratePhysicalDevices(in, &n, all) < 0) return got;
  for (i = 0; i < n && !got; i++)
  {
    VkPhysicalDeviceIDProperties id; VkPhysicalDeviceProperties2 p; VkExtensionProperties *e; int have = 0; memset(&id, 0, sizeof id); memset(&p, 0, sizeof p); id.sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_ID_PROPERTIES; p.sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PROPERTIES_2; p.pNext = &id; vGetPhysicalDeviceProperties2(all[i], &p);
    if (!id.deviceLUIDValid || memcmp(id.deviceLUID, &s.AdapterLuid, 8) || p.properties.apiVersion < VK_API_VERSION_1_3) continue; m = 0; vEnumerateDeviceExtensionProperties(all[i], NULL, &m, NULL); e = (VkExtensionProperties *)malloc((m + 1) * sizeof *e); if (!e) continue; vEnumerateDeviceExtensionProperties(all[i], NULL, &m, e);
    for (k = 0; k < m; k++) have |= !strcmp(e[k].extensionName, "VK_KHR_external_memory_win32") ? 1 : !strcmp(e[k].extensionName, "VK_KHR_external_semaphore_win32") ? 2 : 0; free(e); if (have == 3) got = all[i];
  }
  return got;
}
static int vk_first(VkInstance in)
{
#define VKP(n) if (!(v##n = (PFN_vk##n)(void *)vkfind(in, "vk" #n))) return 0;
  VKF(VKP) return 1;
#undef VKP
}
/* Asked before the core settles on Vulkan: later there is no way back to Direct3D 12. */
static int vk_known;
static int vk_can(void)
{ VkApplicationInfo a; VkInstanceCreateInfo c; VkInstance in = NULL; HMODULE m; if (!card()) return 0; if (vk_known) return vk_known > 0; vk_known = -1; if (!(m = LoadLibraryW(L"vulkan-1.dll")) || !(vkfind = (PFN_vkGetInstanceProcAddr)(void *)GetProcAddress(m, "vkGetInstanceProcAddr")) || !(vkmake = (PFN_vkCreateInstance)(void *)vkfind(NULL, "vkCreateInstance"))) return 0;
  memset(&a, 0, sizeof a); memset(&c, 0, sizeof c); a.sType = VK_STRUCTURE_TYPE_APPLICATION_INFO; a.apiVersion = VK_API_VERSION_1_3; c.sType = VK_STRUCTURE_TYPE_INSTANCE_CREATE_INFO; c.pApplicationInfo = &a; if (vkmake(&c, NULL, &in) != VK_SUCCESS) return 0;
  if (vk_first(in) && vk_same(in)) vk_known = 1; if (vDestroyInstance) vDestroyInstance(in, NULL); return vk_known > 0;
}
static VkInstance vk_instance(void *o, const VkInstanceCreateInfo *c) { VkInstance in = NULL; (void)o; return vkmake(c, NULL, &in) == VK_SUCCESS ? in : NULL; }
static VkDevice vk_device(VkPhysicalDevice g, void *o, const VkDeviceCreateInfo *c)
{
  static const char *const more[2] = { "VK_KHR_external_memory_win32", "VK_KHR_external_semaphore_win32" }; VkDeviceCreateInfo d = *c; const char **names = (const char **)malloc((c->enabledExtensionCount + 2) * sizeof *names); uint32_t i, n = c->enabledExtensionCount; int k; VkDevice r = NULL; VkResult e; (void)o; if (!names) return NULL;
  for (i = 0; i < n; i++) names[i] = c->ppEnabledExtensionNames[i]; for (k = 0; k < 2; k++) { for (i = 0; i < c->enabledExtensionCount && strcmp(names[i], more[k]); i++) { } if (i == c->enabledExtensionCount) names[n++] = more[k]; }
  d.enabledExtensionCount = n; d.ppEnabledExtensionNames = names; e = vCreateDevice(g, &d, NULL, &r); free((void *)names); if (e != VK_SUCCESS) { note("Vulkan: no device (%d)", (int)e); return NULL; } return r;
}
static void vk_given(void *h, const struct retro_vulkan_image *i, uint32_t n, const VkSemaphore *s, uint32_t f) { (void)h; (void)n; (void)s; (void)f; vkgiven = i; }
static uint32_t vk_index(void *h) { (void)h; return (uint32_t)vkat; } static uint32_t vk_mask(void *h) { (void)h; return 7; } static void vk_turn(void *h) { (void)h; vk_wait(vkat); }
static void vk_cmds(void *h, uint32_t n, const VkCommandBuffer *c) { (void)h; (void)n; (void)c; } static void vk_signal(void *h, VkSemaphore s) { (void)h; (void)s; }
static int vk_open(void)
{
  struct retro_vulkan_context c; ID3D11Device5 *d5 = NULL; HANDLE f = NULL; HRESULT e; int i; VkCommandPoolCreateInfo p; VkCommandBufferAllocateInfo a; VkFenceCreateInfo fc; VkSemaphoreCreateInfo s; VkImportSemaphoreWin32HandleInfoKHR im; VkResult r = VK_SUCCESS; const char *at = "instance"; if (!vklocks) { InitializeCriticalSection(&vklock); vklocks = 1; }
  if (!talks || talk.interface_version < 2 || !talk.create_instance || !talk.create_device2) goto bad; vki = talk.create_instance(vkfind, talk.get_application_info ? talk.get_application_info() : NULL, vk_instance, NULL); if (!vki || !vk_first(vki)) goto bad;
  at = "card"; if (!(vkg = vk_same(vki))) goto bad; at = "device"; memset(&c, 0, sizeof c); if (!talk.create_device2(&c, vki, vkg, VK_NULL_HANDLE, vkfind, vk_device, NULL)) goto bad; vkd = c.device; vkq = c.queue; vkf = c.queue_family_index;
  at = "functions";
#define VKP(n) if (!(v##n = (PFN_vk##n)(void *)vGetDeviceProcAddr(vkd, "vk" #n))) goto bad;
  VKD(VKP)
#undef VKP
  at = "commands"; memset(&p, 0, sizeof p); p.sType = VK_STRUCTURE_TYPE_COMMAND_POOL_CREATE_INFO; p.flags = VK_COMMAND_POOL_CREATE_RESET_COMMAND_BUFFER_BIT; p.queueFamilyIndex = vkf; if ((r = vCreateCommandPool(vkd, &p, NULL, &vkpool)) != VK_SUCCESS) goto bad; memset(&fc, 0, sizeof fc); fc.sType = VK_STRUCTURE_TYPE_FENCE_CREATE_INFO;
  memset(&a, 0, sizeof a); a.sType = VK_STRUCTURE_TYPE_COMMAND_BUFFER_ALLOCATE_INFO; a.commandPool = vkpool; a.commandBufferCount = 1; for (i = 0; i < 3; i++) if ((r = vAllocateCommandBuffers(vkd, &a, &vkw[i].cmd)) != VK_SUCCESS || (r = vCreateFence(vkd, &fc, NULL, &vkw[i].done)) != VK_SUCCESS) goto bad;
  at = "shared fence"; if (FAILED(e = ID3D11Device_QueryInterface(dev, &IID_ID3D11Device5, (void **)&d5)) || FAILED(e = ID3D11DeviceContext_QueryInterface(ctx, &IID_ID3D11DeviceContext4, (void **)&ctx4)) || FAILED(e = ID3D11Device5_CreateFence(d5, 0, D3D11_FENCE_FLAG_SHARED, &IID_ID3D11Fence, (void **)&fence)) || FAILED(e = ID3D11Fence_CreateSharedHandle(fence, NULL, GENERIC_ALL, NULL, &f))) { r = (VkResult)e; goto bad; }
  memset(&s, 0, sizeof s); s.sType = VK_STRUCTURE_TYPE_SEMAPHORE_CREATE_INFO; if ((r = vCreateSemaphore(vkd, &s, NULL, &vksem)) != VK_SUCCESS) goto bad; memset(&im, 0, sizeof im); im.sType = VK_STRUCTURE_TYPE_IMPORT_SEMAPHORE_WIN32_HANDLE_INFO_KHR; im.semaphore = vksem; im.handleType = VK_EXTERNAL_SEMAPHORE_HANDLE_TYPE_D3D12_FENCE_BIT; im.handle = f; if ((r = vImportSemaphoreWin32HandleKHR(vkd, &im)) != VK_SUCCESS) goto bad; CloseHandle(f); DROP(d5);
  memset(&facevk, 0, sizeof facevk); facevk.interface_type = RETRO_HW_RENDER_INTERFACE_VULKAN; facevk.interface_version = RETRO_HW_RENDER_INTERFACE_VULKAN_VERSION; facevk.handle = &facevk; facevk.instance = vki; facevk.gpu = c.gpu; facevk.device = vkd; facevk.get_device_proc_addr = vGetDeviceProcAddr; facevk.get_instance_proc_addr = vkfind; facevk.queue = vkq; facevk.queue_index = vkf;
  facevk.set_image = vk_given; facevk.get_sync_index = vk_index; facevk.get_sync_index_mask = vk_mask; facevk.set_command_buffers = vk_cmds; facevk.wait_sync_index = vk_turn; facevk.lock_queue = vk_lock; facevk.unlock_queue = vk_unlock; facevk.set_signal_semaphore = vk_signal; note("Vulkan for the core"); return 1;
bad: note("Vulkan: no %s (%d)", at, (int)r); vk_known = -1; DROP(d5); if (f) CloseHandle(f); vk_close(); return 0;
}
static int vk_size(unsigned w, unsigned h)
{
  int i; HRESULT e = S_OK; VkResult r = VK_SUCCESS; if (shares && texd.Width == w && texd.Height == h) return 1; vk_forget();
  texd.Width = w; texd.Height = h; texd.MipLevels = texd.ArraySize = 1; texd.Format = DXGI_FORMAT_R8G8B8A8_UNORM; texd.SampleDesc.Count = 1; texd.BindFlags = D3D11_BIND_SHADER_RESOURCE | D3D11_BIND_RENDER_TARGET; texd.MiscFlags = D3D11_RESOURCE_MISC_SHARED | D3D11_RESOURCE_MISC_SHARED_NTHANDLE;
  for (i = 0; i < 3 && SUCCEEDED(e) && r == VK_SUCCESS; i++)
  {
    IDXGIResource1 *x = NULL; HANDLE m = NULL; VkExternalMemoryImageCreateInfo ex; VkImageCreateInfo c; VkMemoryRequirements q; VkMemoryWin32HandlePropertiesKHR hp; VkImportMemoryWin32HandleInfoKHR im; VkMemoryDedicatedAllocateInfo de; VkMemoryAllocateInfo al; VkPhysicalDeviceMemoryProperties mp; uint32_t t, bits, best = 99;
    if (SUCCEEDED(e = ID3D11Device_CreateTexture2D(dev, &texd, NULL, &three[i].tex)) && SUCCEEDED(e = ID3D11Device_CreateShaderResourceView(dev, (ID3D11Resource *)three[i].tex, NULL, &three[i].view)) && SUCCEEDED(e = ID3D11Texture2D_QueryInterface(three[i].tex, &IID_IDXGIResource1, (void **)&x))) e = IDXGIResource1_CreateSharedHandle(x, NULL, DXGI_SHARED_RESOURCE_READ | DXGI_SHARED_RESOURCE_WRITE, NULL, &m); DROP(x); if (FAILED(e)) break;
    memset(&ex, 0, sizeof ex); ex.sType = VK_STRUCTURE_TYPE_EXTERNAL_MEMORY_IMAGE_CREATE_INFO; ex.handleTypes = VK_EXTERNAL_MEMORY_HANDLE_TYPE_D3D11_TEXTURE_BIT; memset(&c, 0, sizeof c); c.sType = VK_STRUCTURE_TYPE_IMAGE_CREATE_INFO; c.pNext = &ex; c.imageType = VK_IMAGE_TYPE_2D; c.format = VK_FORMAT_R8G8B8A8_UNORM; c.extent.width = w; c.extent.height = h; c.extent.depth = 1; c.mipLevels = c.arrayLayers = 1;
    c.samples = VK_SAMPLE_COUNT_1_BIT; c.tiling = VK_IMAGE_TILING_OPTIMAL; c.usage = VK_IMAGE_USAGE_TRANSFER_DST_BIT | VK_IMAGE_USAGE_SAMPLED_BIT | VK_IMAGE_USAGE_COLOR_ATTACHMENT_BIT; c.sharingMode = VK_SHARING_MODE_EXCLUSIVE; r = vCreateImage(vkd, &c, NULL, &vkw[i].img);
    if (r == VK_SUCCESS)
    {
      vGetImageMemoryRequirements(vkd, vkw[i].img, &q); memset(&hp, 0, sizeof hp); hp.sType = VK_STRUCTURE_TYPE_MEMORY_WIN32_HANDLE_PROPERTIES_KHR; bits = q.memoryTypeBits; if (vGetMemoryWin32HandlePropertiesKHR(vkd, VK_EXTERNAL_MEMORY_HANDLE_TYPE_D3D11_TEXTURE_BIT, m, &hp) == VK_SUCCESS && (bits & hp.memoryTypeBits)) bits &= hp.memoryTypeBits;
      vGetPhysicalDeviceMemoryProperties(vkg, &mp); for (t = 0; t < mp.memoryTypeCount; t++) if (bits >> t & 1) { if (best == 99) best = t; if (mp.memoryTypes[t].propertyFlags & VK_MEMORY_PROPERTY_DEVICE_LOCAL_BIT) { best = t; break; } }
      memset(&im, 0, sizeof im); im.sType = VK_STRUCTURE_TYPE_IMPORT_MEMORY_WIN32_HANDLE_INFO_KHR; im.handleType = VK_EXTERNAL_MEMORY_HANDLE_TYPE_D3D11_TEXTURE_BIT; im.handle = m; memset(&de, 0, sizeof de); de.sType = VK_STRUCTURE_TYPE_MEMORY_DEDICATED_ALLOCATE_INFO; de.pNext = &im; de.image = vkw[i].img;
      memset(&al, 0, sizeof al); al.sType = VK_STRUCTURE_TYPE_MEMORY_ALLOCATE_INFO; al.pNext = &de; al.allocationSize = q.size; al.memoryTypeIndex = best; r = best == 99 ? VK_ERROR_FEATURE_NOT_PRESENT : vAllocateMemory(vkd, &al, NULL, &vkw[i].mem); if (r == VK_SUCCESS) r = vBindImageMemory(vkd, vkw[i].img, vkw[i].mem, 0);
    }
    if (m) CloseHandle(m);
  }
  if (FAILED(e) || r != VK_SUCCESS) { note("Vulkan: no picture of %u x %u: 0x%08X, %d", w, h, (unsigned)e, (int)r); vk_forget(); return 0; } ID3D11DeviceContext_Flush(ctx); shares = 3; note("Vulkan: pictures of %u x %u", w, h); return 1;
}
static void take_vk(unsigned w, unsigned h)
{
  VkCommandBufferBeginInfo b; VkImageMemoryBarrier m[2]; VkImageCopy c; VkD3D12FenceSubmitInfoKHR v; VkSubmitInfo s; VkResult r; int n = vkat, i; uint64_t to; if (!vkgiven || !vkd || vklost || !vk_size(w, h)) return; vk_wait(n); vResetFences(vkd, 1, &vkw[n].done); vkw[n].used = 0;
  memset(&b, 0, sizeof b); b.sType = VK_STRUCTURE_TYPE_COMMAND_BUFFER_BEGIN_INFO; b.flags = VK_COMMAND_BUFFER_USAGE_ONE_TIME_SUBMIT_BIT; if (vBeginCommandBuffer(vkw[n].cmd, &b) != VK_SUCCESS) return; memset(m, 0, sizeof m);
  for (i = 0; i < 2; i++) { m[i].sType = VK_STRUCTURE_TYPE_IMAGE_MEMORY_BARRIER; m[i].srcQueueFamilyIndex = m[i].dstQueueFamilyIndex = VK_QUEUE_FAMILY_IGNORED; m[i].subresourceRange.aspectMask = VK_IMAGE_ASPECT_COLOR_BIT; m[i].subresourceRange.levelCount = m[i].subresourceRange.layerCount = 1; }
  m[0].image = vkgiven->create_info.image; m[0].oldLayout = vkgiven->image_layout; m[0].newLayout = VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL; m[0].srcAccessMask = VK_ACCESS_MEMORY_WRITE_BIT; m[0].dstAccessMask = VK_ACCESS_TRANSFER_READ_BIT; m[1].image = vkw[n].img; m[1].oldLayout = VK_IMAGE_LAYOUT_UNDEFINED; m[1].newLayout = VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL; m[1].dstAccessMask = VK_ACCESS_TRANSFER_WRITE_BIT;
  vCmdPipelineBarrier(vkw[n].cmd, VK_PIPELINE_STAGE_ALL_COMMANDS_BIT, VK_PIPELINE_STAGE_TRANSFER_BIT, 0, 0, NULL, 0, NULL, 2, m); memset(&c, 0, sizeof c); c.srcSubresource.aspectMask = c.dstSubresource.aspectMask = VK_IMAGE_ASPECT_COLOR_BIT; c.srcSubresource.layerCount = c.dstSubresource.layerCount = 1; c.extent.width = w; c.extent.height = h; c.extent.depth = 1;
  vCmdCopyImage(vkw[n].cmd, m[0].image, VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL, m[1].image, VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL, 1, &c);
  m[0].oldLayout = VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL; m[0].newLayout = vkgiven->image_layout; m[0].srcAccessMask = VK_ACCESS_TRANSFER_READ_BIT; m[0].dstAccessMask = VK_ACCESS_MEMORY_READ_BIT; m[1].oldLayout = VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL; m[1].newLayout = VK_IMAGE_LAYOUT_GENERAL; m[1].srcAccessMask = VK_ACCESS_TRANSFER_WRITE_BIT; m[1].dstAccessMask = 0; m[1].srcQueueFamilyIndex = vkf; m[1].dstQueueFamilyIndex = VK_QUEUE_FAMILY_EXTERNAL;
  vCmdPipelineBarrier(vkw[n].cmd, VK_PIPELINE_STAGE_TRANSFER_BIT, VK_PIPELINE_STAGE_ALL_COMMANDS_BIT, 0, 0, NULL, 0, NULL, 2, m); if (vEndCommandBuffer(vkw[n].cmd) != VK_SUCCESS) return;
  to = reached + 1; memset(&v, 0, sizeof v); v.sType = VK_STRUCTURE_TYPE_D3D12_FENCE_SUBMIT_INFO_KHR; v.signalSemaphoreValuesCount = 1; v.pSignalSemaphoreValues = &to; memset(&s, 0, sizeof s); s.sType = VK_STRUCTURE_TYPE_SUBMIT_INFO; s.pNext = &v; s.commandBufferCount = 1; s.pCommandBuffers = &vkw[n].cmd; s.signalSemaphoreCount = 1; s.pSignalSemaphores = &vksem;
  vk_lock(NULL); r = vQueueSubmit(vkq, 1, &s, vkw[n].done); vk_unlock(NULL); if (r != VK_SUCCESS) { if (!vklost) note("Vulkan: a picture was not taken (%d)", (int)r); if (r == VK_ERROR_DEVICE_LOST) vklost = 1; return; } vkw[n].used = 1; reached = to; ID3D11DeviceContext4_Wait(ctx4, fence, reached);
  front = n; vkat = (n + 1) % 3; pic.hard = 1; pic.view = three[n].view; pic.wide = pic.tex_wide = (int)w; pic.high = pic.tex_high = (int)h; pic.flip = 0; pic.fresh++;
}
static void keep_soft(const void *data, size_t n) { if (soft_size < n) { free(soft); soft = (unsigned char *)malloc(n); soft_size = soft ? n : 0; } if (soft && data) memcpy(soft, data, n); }
static void take_gl(unsigned w, unsigned h)
{
  if (w > gw) w = gw; if (h > gh) h = gh; pic.wide = (int)w; pic.high = (int)h; pic.tex_wide = (int)gw; pic.tex_high = (int)gh; pic.flip = hw.bottom_left;
  if (shares) { pic.hard = 1; drew_any = 1; return; }
  if (!readback) return; keep_soft(NULL, (size_t)w * h * 4); if (!soft) return; BindFB(0x8CA8, fbo); glPixelStorei(GL_PACK_ALIGNMENT, 4); glPixelStorei(GL_PACK_ROW_LENGTH, 0); glReadPixels(0, 0, w, h, 0x80E1, GL_UNSIGNED_BYTE, readback);
  { unsigned y; for (y = 0; y < h; y++) memcpy(soft + (size_t)y * w * 4, readback + (size_t)(pic.flip ? h - 1 - y : y) * w * 4, (size_t)w * 4); } pic.hard = 0; pic.data = soft; pic.pitch = (int)w * 4; pic.format = 1; pic.flip = 0; pic.fresh++;
}

/* ---- what the core calls while it runs */
static const char *value(const char *key);
/* Only the exact renderer: other cores that offer Vulkan keep what they have. */
static int vk_asks(void) { const char *r = value("pcsx2_renderer"); return r && !strcmp(r, "paraLLEl-GS") && !GetEnvironmentVariableA("LOUNGE_D3D12", NULL, 0); }
static void video(const void *data, unsigned w, unsigned h, size_t pitch)
{
  if (!data || !w || !h) return; if (data == (const void *)-1) { if (hw_on == 1) take_d3d(w, h); else if (hw_on == 2) take_gl(w, h); else if (hw_on == 3) take_d12(w, h); else if (hw_on == 4) take_vk(w, h); return; }
  if (pitch > 65536 || h > 16384) return; keep_soft(NULL, pitch * h); if (!soft) return; memcpy(soft, data, pitch * (h - 1) + (size_t)w * (format == 1 ? 4 : 2)); pic.hard = 0; pic.data = soft; pic.wide = (int)w; pic.high = (int)h; pic.pitch = (int)pitch; pic.format = format; pic.fresh++;
}
/* Some cores send their sound from a thread of their own, also between two frames. */
static size_t batch(const short *d, size_t n) { if (n > 1 << 18) return n; AcquireSRWLockExclusive(&ears); if (sounds > 1 << 20) sounds = 0; if (sounds + (int)n * 2 > sound_room) { int room = (sounds + (int)n * 2) * 2; short *s = (short *)realloc(sound, room * sizeof *s); if (!s) { ReleaseSRWLockExclusive(&ears); return n; } sound = s; sound_room = room; } memcpy(sound + sounds, d, n * 4); sounds += (int)n * 2; ReleaseSRWLockExclusive(&ears); return n; }
static void sample(short l, short r) { short s[2]; s[0] = l; s[1] = r; batch(s, 1); }
static void poll(void) { }
static short state(unsigned port, unsigned device, unsigned index, unsigned id)
{
  if (port >= 4) return 0; device &= 0xFF; if (device == 1) return id == 256 ? (short)keys[port] : id < 16 ? keys[port] >> id & 1 : 0;
  if (device == 5) { if (index < 2 && id < 2) return axes[port][index * 2 + id]; if (index == 2 && id < 16) return id == 12 || id == 13 ? pulls[port][id - 12] : keys[port] >> id & 1 ? 0x7FFF : 0; } return 0;
}
static bool rumble(unsigned port, int effect, unsigned short strength) { if (port >= 4 || effect < 0 || effect > 1) return false; buzz[port][effect] = strength; return true; }
static const char *value(const char *key) { struct option *o; for (o = options; o; o = o->next) if (!strcmp(o->key, key)) return o->value; return NULL; }
static void memory_map(const struct retro_memory_map *m)
{
  unsigned i; struct retro_memory_descriptor *d; free((void *)map.descriptors); memset(&map, 0, sizeof map); if (!m || !m->num_descriptors || m->num_descriptors > 256) return; d = (struct retro_memory_descriptor *)malloc(m->num_descriptors * sizeof *d); if (!d) return;
  for (i = 0; i < m->num_descriptors; i++) { d[i] = m->descriptors[i]; d[i].addrspace = NULL; } map.descriptors = d; map.num_descriptors = m->num_descriptors;
}
static bool env(unsigned what, void *data)
{
  switch (what & 0xFFFF)
  {
    case 3: *(bool *)data = true; return true;                 /* the same picture may come twice as "no change" */
    case 6: { const char *s = *(const char **)data; if (s) core_log(3, "%s", s); return true; }
    case 9: case 30: *(const char **)data = sysdir; return true;
    case 19: *(const char **)data = self; return true;
    case 31: *(const char **)data = savedir; return true;
    case 10: { int f = *(int *)data; if (f < 0 || f > 2) return false; format = f; return true; }
    case 13: memset(&disc, 0, sizeof disc); memcpy(&disc, data, 7 * sizeof(void *)); return true;
    case 58: memcpy(&disc, data, sizeof disc); return true;
    case 57: *(unsigned *)data = 1; return true;
    case 14:
    {
      struct hw *h = (struct hw *)data; if (!usual()) return false; if (hw_on) { note("The core wants another way of drawing in the middle of a game"); return false; } hw = *h;
      if (h->type == 7) { if (!card()) return false; hw_on = 1; } else if (h->type == 1 || h->type == 3) { if (!gl_open()) return false; hw_on = 2; } else if (h->type == 9) { if (!d12_open()) return false; hw_on = 3; } else if (h->type == 6) { if (!vk_asks() || !vk_can()) return false; hw_on = 4; } else return false; h->framebuffer = framebuffer; h->proc = find; if (hw_on == 2 && hud_asks()) h->proc = find_hud; hw.framebuffer = framebuffer; hw.proc = h->proc; return true;
    }
    case 43: { const struct retro_hw_render_context_negotiation_interface_vulkan *t = (const struct retro_hw_render_context_negotiation_interface_vulkan *)data; if (hw_on != 4 || !t || t->interface_type != RETRO_HW_RENDER_CONTEXT_NEGOTIATION_INTERFACE_VULKAN) return false; talk = *t; talks = 1; return true; }
    case 41: if (hw_on == 4) { if (!vkd) return false; *(const struct retro_hw_render_interface_vulkan **)data = &facevk; return true; } if (hw_on == 3) { *(const struct hw_d3d12 **)data = &face12; return true; } if (hw_on != 1) return false; *(const struct hw_d3d **)data = &face; return true;
    case 15: { struct variable *v = (struct variable *)data; v->value = v->key ? value(v->key) : NULL; return v->value != NULL; }
    case 17: *(bool *)data = InterlockedExchange(&updated, 0) != 0; return true;
    case 23: *(void **)data = (void *)rumble; return true;
    case 27: *(void **)data = (void *)core_log; return true;
    case 32: av = *(struct av *)data; av_new = 1; return true;
    case 37: av.shape.wide = ((struct shape *)data)->wide; av.shape.high = ((struct shape *)data)->high; av.shape.aspect = ((struct shape *)data)->aspect; av_new |= 2; return true;
    case 36: memory_map((const struct retro_memory_map *)data); return true;
    case 39: *(unsigned *)data = 0; return true;                        /* English */
    case 42: case 8: case 18: case 34: return true;
    case 47: *(int *)data = 3; return true;
    case 49: *(bool *)data = fast != 0; return true;
    case 51: return true;
    case 52: *(unsigned *)data = 0; return true;                        /* options in the plain form of case 16 */
    case 56: *(unsigned *)data = 7; return true;                        /* Direct3D 11 where there is a choice */
    case 61: *(unsigned *)data = 2; return true;
    case 11: case 16: case 35: return usual() ? ask(what & 0xFFFF, data) != 0 : false;
    default: core_log(1, "asked for %u, not here", what & 0xFFFF); return false;
  }
}
static bool env_first(unsigned what, void *data) { if ((what & 0xFFFF) == 44 || (what & 0xFFFF) == 42) return true; if (!data && (what & 0xFFFF) != 8 && (what & 0xFFFF) != 16 && (what & 0xFFFF) != 18 && (what & 0xFFFF) != 36 && (what & 0xFFFF) != 51) return false; return env(what, data); }

/* ---- a core that gives up
   A failed check inside a core shows a box of Windows and ends the program. Lounge hears of it first. The thread that failed never goes on. */
typedef void (CALLBACK *fell_fn)(const char *); static fell_fn fell;
static void gave_up(const char *what, const char *file, unsigned line) { char b[600]; _snprintf(b, sizeof b - 1, "%s (%s, %u)", what, file, line); b[sizeof b - 1] = 0; if (fell) fell(b); for (;;) Sleep(INFINITE); }
static void gave_up_plain(void) { gave_up("abort", "?", 0); }
/* A crash on a thread of the core's own, which nothing else would catch. */
static LONG WINAPI crashed(EXCEPTION_POINTERS *p)
{
  static LONG once; char b[1000], name[MAX_PATH] = "?"; HMODULE m = NULL; void *at = p->ExceptionRecord->ExceptionAddress; if (InterlockedExchange(&once, 1)) return EXCEPTION_CONTINUE_SEARCH;
  if (GetModuleHandleExA(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT, (LPCSTR)at, &m)) GetModuleFileNameA(m, name, MAX_PATH - 1);
  _snprintf(b, sizeof b - 1, "crash %08lx in %.200s + %llx", p->ExceptionRecord->ExceptionCode, strrchr(name, 92) ? strrchr(name, 92) + 1 : name, m ? (unsigned long long)((char *)at - (char *)m) : (unsigned long long)at); b[sizeof b - 1] = 0;
  /* who called it, as far as can be told */
  {
    CONTEXT c = *p->ContextRecord; int i; for (i = 0; i < 24 && c.Rip; i++)
    {
      DWORD64 base; void *data; DWORD64 frame; char at_[80]; PRUNTIME_FUNCTION f = RtlLookupFunctionEntry(c.Rip, &base, NULL); if (!f) { if (i || !c.Rsp) break; c.Rip = *(DWORD64 *)c.Rsp; c.Rsp += 8; continue; }
      RtlVirtualUnwind(UNW_FLAG_NHANDLER, base, c.Rip, f, &c, &data, &frame, NULL); name[0] = 0; if (!c.Rip || !GetModuleHandleExA(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT, (LPCSTR)c.Rip, &m)) break; GetModuleFileNameA(m, name, MAX_PATH - 1);
      _snprintf(at_, sizeof at_ - 1, " < %.24s+%llx", strrchr(name, 92) ? strrchr(name, 92) + 1 : name, (unsigned long long)(c.Rip - (DWORD64)m)); at_[79] = 0; if (strlen(b) + strlen(at_) + 1 >= sizeof b) break; strcat(b, at_);
    }
  }
  if (fell) fell(b); return EXCEPTION_CONTINUE_SEARCH;
}
static void swap_import(unsigned char *m, IMAGE_NT_HEADERS *nt, const char *name, void *to)
{
  IMAGE_DATA_DIRECTORY d = nt->OptionalHeader.DataDirectory[IMAGE_DIRECTORY_ENTRY_IMPORT]; IMAGE_IMPORT_DESCRIPTOR *i; if (!d.VirtualAddress) return;
  for (i = (IMAGE_IMPORT_DESCRIPTOR *)(m + d.VirtualAddress); i->Name; i++)
  {
    IMAGE_THUNK_DATA *n, *f; if (!i->OriginalFirstThunk) continue; n = (IMAGE_THUNK_DATA *)(m + i->OriginalFirstThunk); f = (IMAGE_THUNK_DATA *)(m + i->FirstThunk);
    for (; n->u1.AddressOfData; n++, f++) { DWORD was; if (IMAGE_SNAP_BY_ORDINAL(n->u1.Ordinal) || strcmp((char *)((IMAGE_IMPORT_BY_NAME *)(m + n->u1.AddressOfData))->Name, name)) continue; if (VirtualProtect(f, sizeof *f, PAGE_READWRITE, &was)) { f->u1.Function = (ULONGLONG)to; VirtualProtect(f, sizeof *f, was, &was); } }
  }
}
/* xemu gives up when a game draws into an area wider than its lines in memory, but only above the original resolution: at that one it goes on, and nothing is wrong
   (xemu-project/xemu issue 3119; GTA III, Enter the Matrix). The check is found by its text: a jump to a block that loads line, file and this text for _assert. */
static int skip_check(unsigned char *m, IMAGE_NT_HEADERS *nt, const char *text, int jump)
{
  IMAGE_SECTION_HEADER *s = IMAGE_FIRST_SECTION(nt); int i, k, blocks = 0, done = 0; size_t len = strlen(text) + 1; unsigned char *p, *end, *block[16];
  for (i = 0; i < nt->FileHeader.NumberOfSections; i++) if (s[i].Characteristics & IMAGE_SCN_MEM_EXECUTE)
    for (p = m + s[i].VirtualAddress + 13, end = m + s[i].VirtualAddress + s[i].Misc.VirtualSize - 7; p < end; p++) if (p[0] == 0x48 && p[1] == 0x8D && p[2] == 0x0D && p[-7] == 0x48 && p[-6] == 0x8D && p[-5] == 0x15 && p[-13] == 0x41 && p[-12] == 0xB8)
    { unsigned char *t = p + 7 + *(int *)(p + 3); if (t >= m && t + len <= m + nt->OptionalHeader.SizeOfImage && !memcmp(t, text, len) && blocks < 16) block[blocks++] = p - 13; }
  if (!blocks) return 0;
  for (i = 0; i < nt->FileHeader.NumberOfSections; i++) if (s[i].Characteristics & IMAGE_SCN_MEM_EXECUTE)
    for (p = m + s[i].VirtualAddress, end = p + s[i].Misc.VirtualSize - 6; p < end; p++) if (p[0] == 0x0F && p[1] == jump) for (k = 0; k < blocks; k++) if (p + 6 + *(int *)(p + 2) == block[k])
    { DWORD was; if (VirtualProtect(p, 6, PAGE_EXECUTE_READWRITE, &was)) { static const unsigned char nop[6] = { 0x66, 0x0F, 0x1F, 0x44, 0, 0 }; memcpy(p, nop, 6); VirtualProtect(p, 6, was, &was); FlushInstructionCache(GetCurrentProcess(), p, 6); done++; } }
  return done;
}
/* The other half of the same fault: a line is read back wider than the memory for it, OpenGL refuses, and the core stops at the next check for errors. Read what fits. */
typedef void (APIENTRY *read_t)(GLint, GLint, GLsizei, GLsizei, GLenum, GLenum, void *); static read_t real_read;
static void APIENTRY read_pixels(GLint x, GLint y, GLsizei w, GLsizei h, GLenum f, GLenum t, void *to) { GLint line = 0; glGetIntegerv(GL_PACK_ROW_LENGTH, &line); real_read(x, y, line > 0 && w > line ? line : w, h, f, t, to); }
/* At the end the core deletes what it asked the card about hidden things, and the driver of AMD crashes over it when some are still on their way. The context goes right after, and they with it. */
typedef void (APIENTRY *delete_t)(GLsizei, const GLuint *); static delete_t real_delete; static volatile LONG ending;
static void APIENTRY delete_queries(GLsizei n, const GLuint *q) { if (!ending) real_delete(n, q); }
static PROC WINAPI look_up_gl(const char *name) { PROC p = wglGetProcAddress(name); if (p && (!strcmp(name, "glDeleteQueries") || !strcmp(name, "glDeleteQueriesARB"))) { real_delete = (delete_t)p; note("glDeleteQueries is Lounge's"); return (PROC)delete_queries; } return (PROC)hud_named(name, (void *)p); }
static FARPROC WINAPI look_up(HMODULE m, const char *name) { FARPROC p = GetProcAddress(m, name); if (!p || !((ULONG_PTR)name >> 16)) return p; if (!strcmp(name, "wglGetProcAddress")) return (FARPROC)look_up_gl; if (!strcmp(name, "glReadPixels")) { real_read = (read_t)p; note("glReadPixels is Lounge's"); return (FARPROC)read_pixels; } return (FARPROC)hud_named(name, (void *)p); }
OUT int co_guard(HMODULE dll, fell_fn f, int xbox)
{
  unsigned char *m = (unsigned char *)dll; IMAGE_NT_HEADERS *nt = (IMAGE_NT_HEADERS *)(m + ((IMAGE_DOS_HEADER *)m)->e_lfanew); fell = f; ending = 0; swap_import(m, nt, "_assert", (void *)gave_up); swap_import(m, nt, "abort", (void *)gave_up_plain);
  if (xbox & 4) { swap_import(m, nt, "GetProcAddress", (void *)look_up); swap_import(m, nt, "wglGetProcAddress", (void *)look_up_gl); }
  if (xbox & 4 && hud_asks()) { static const char *const n[] = { "glTexImage2D", "glTexSubImage2D", "glDrawArrays", "glBindTexture", "glEnable", "glDisable", "glDepthFunc", "glViewport", "glClear", "glDeleteTextures" }; HMODULE o = LoadLibraryW(L"opengl32.dll"); int i; for (i = 0; i < 10; i++) { void *p = (void *)GetProcAddress(o, n[i]); if (p) swap_import(m, nt, n[i], hud_named(n[i], p)); } }
  SetUnhandledExceptionFilter(crashed); if (xbox == 8) { const struct swapped *s; if (!disc_can()) return 0; for (s = disc_calls; s->name; s++) swap_import(m, nt, s->name, s->with); return 0; } if (!xbox) return 0;
  /* An error OpenGL still remembers from an earlier call is no reason to end the game either. */
  { int errors = !(xbox & 2) ? 0 : skip_check(m, nt, "glGetError() == GL_NO_ERROR", 0x85), wide = !(xbox & 1) ? 0 : skip_check(m, nt, "surface->pitch >= (surface->width * surface->fmt.bytes_per_pixel)", 0x82); return wide | errors << 8; }
}

/* ---- what Lounge calls, all on the thread that runs the game */
OUT void co_open(const char *system, const char *saves, const char *file, say_fn s, ask_fn a)
{
  { const char *l = getenv("LOUNGE_CORE_LOG"); least = l ? atoi(l) : 3; } home = GetCurrentThreadId(); GetCurrentThreadStackLimits(&low, &top); say = s; ask = a; strncpy(sysdir, system, 1023); strncpy(savedir, saves, 1023); strncpy(self, file, 1023);
  memset(&av, 0, sizeof av); memset(&pic, 0, sizeof pic); memset(&disc, 0, sizeof disc); memset(&hw, 0, sizeof hw); memset(keys, 0, sizeof keys); memset(axes, 0, sizeof axes); memset(pulls, 0, sizeof pulls); memset((void *)buzz, 0, sizeof buzz); av_new = 0; format = 0; hw_on = 0; sounds = 0; updated = 0; fast = 0; memory_map(NULL);
}
OUT void *co_call(int which) { return which == 0 ? (void *)env_first : which == 1 ? (void *)video : which == 2 ? (void *)sample : which == 3 ? (void *)batch : which == 4 ? (void *)poll : (void *)state; }
/* A value the core may still hold stays until the end. */
OUT void co_set(const char *key, const char *val)
{
  struct option *o, *was; for (o = options; o; o = o->next) if (!strcmp(o->key, key)) break; if (o && !strcmp(o->value, val)) return;
  if (o) { was = (struct option *)calloc(1, sizeof *was); if (was) { was->value = o->value; was->next = old; old = was; } o->value = _strdup(val); } else { o = (struct option *)calloc(1, sizeof *o); if (!o) return; o->key = _strdup(key); o->value = _strdup(val); o->next = options; options = o; } InterlockedExchange(&updated, 1);
}
/* After retro_load_game: the largest picture, as retro_get_system_av_info gives it. */
OUT int co_begin(const struct av *a) { av = *a; if (hw_on == 4 && !vk_open()) { hw_on = 0; hw.destroy = NULL; return -1; } if (hw_on == 2 && !gl_size(max(a->shape.most_wide, a->shape.wide), max(a->shape.most_high, a->shape.high))) return 0; if (hw_on && hw.reset) hw.reset(); return hw_on; }
OUT void co_run(void (*run)(void), int quick) { fast = quick; hud_start(); if (hw_on == 2) { gl_mine(); hud_bring(); } run(); hud_frame(); if (hw_on == 2) { gl_mine(); gl_done(); } }
/* 0 nothing new, 1 rate and shape, 2 the shape alone */
OUT int co_av(struct av *a) { int n = av_new; if (!n) return 0; av_new = 0; *a = av; if (hw_on == 2 && (n & 1)) gl_size(max(av.shape.most_wide, av.shape.wide), max(av.shape.most_high, av.shape.high)); return n & 1 ? 1 : 2; }
OUT void co_picture(struct picture *p) { *p = pic; }
/* What came since the last time. */
OUT int co_sound(short **p) { int n, room; short *s; AcquireSRWLockExclusive(&ears); n = sounds; s = sound; room = sound_room; sound = heard; sound_room = heard_room; heard = s; heard_room = room; sounds = 0; ReleaseSRWLockExclusive(&ears); *p = heard; return n; }
OUT void co_input(int port, int k, int lx, int ly, int rx, int ry, int l2, int r2) { if (port < 0 || port > 3) return; keys[port] = (unsigned short)k; axes[port][0] = (short)lx; axes[port][1] = (short)ly; axes[port][2] = (short)rx; axes[port][3] = (short)ry; pulls[port][0] = (short)l2; pulls[port][1] = (short)r2; }
OUT int co_buzz(int port) { return buzz[port][0] | buzz[port][1] << 16; }
OUT void co_card(void **d, void **c) { *d = hw_on ? dev : NULL; *c = hw_on ? ctx : NULL; }
/* Lounge draws with settings of its own, so that the core finds everything as it left it. */
OUT void co_ours(int on) { hud_quiet = on; if (!ours || !ctx1) return; if (on && !theirs) ID3D11DeviceContext1_SwapDeviceContextState(ctx1, ours, &theirs); else if (!on && theirs) { ID3D11DeviceContext1_SwapDeviceContextState(ctx1, theirs, NULL); DROP(theirs); } }
OUT int co_lost(void) { return vklost || dev12 && hw_on == 3 && ID3D12Device_GetDeviceRemovedReason(dev12) != S_OK || dev && ID3D11Device_GetDeviceRemovedReason(dev) != S_OK; }
OUT const struct retro_memory_map *co_map(void) { return map.num_descriptors ? &map : NULL; }
OUT int co_discs(int *now) { *now = disc.index ? (int)disc.index() : 0; return disc.count ? (int)disc.count() : 0; }
OUT int co_disc(int i) { return disc.eject && disc.set && disc.eject(true) && disc.set((unsigned)i) && disc.eject(false); }
/* The picture on the graphics card as plain memory: BGRA, four bytes each, from the top. */
OUT int co_read(unsigned char *to)
{
  D3D11_MAPPED_SUBRESOURCE m; D3D11_TEXTURE2D_DESC d; int x, y, swap; ID3D11Texture2D *from = shares ? three[front].tex : tex; if (!pic.hard || !from) return 0; if (!stage) { d = texd; d.BindFlags = d.MiscFlags = 0; d.Usage = D3D11_USAGE_STAGING; d.CPUAccessFlags = D3D11_CPU_ACCESS_READ; if (FAILED(ID3D11Device_CreateTexture2D(dev, &d, NULL, &stage))) return 0; }
  ID3D11DeviceContext_CopyResource(ctx, (ID3D11Resource *)stage, (ID3D11Resource *)from); if (FAILED(ID3D11DeviceContext_Map(ctx, (ID3D11Resource *)stage, 0, D3D11_MAP_READ, 0, &m))) return 0; swap = texd.Format == DXGI_FORMAT_R8G8B8A8_UNORM;
  for (y = 0; y < pic.high; y++) { const unsigned char *s = (const unsigned char *)m.pData + (size_t)(pic.flip ? pic.high - 1 - y : y) * m.RowPitch; unsigned char *t = to + (size_t)y * pic.wide * 4; if (!swap) memcpy(t, s, (size_t)pic.wide * 4); else for (x = 0; x < pic.wide; x++, s += 4, t += 4) { t[0] = s[2]; t[1] = s[1]; t[2] = s[0]; t[3] = 255; } } ID3D11DeviceContext_Unmap(ctx, (ID3D11Resource *)stage, 0); return 1;
}
/* The core's own threads may wait for pictures that hang on what was given to Direct3D last, and with the game over nothing would send that off any more. */
OUT void co_end(void)
{
  cool();
  ending = 1; if (hw_on == 2) { gl_mine(); if (ctx) ID3D11DeviceContext_Flush(ctx); glFinish(); }
  if (hw_on && hw.destroy) hw.destroy(); hw.destroy = NULL; }
OUT void co_close(void)
{
  struct option *o; hud_off(); if (hw_on == 2) gl_close(); if (hw_on == 3) d12_close(); if (hw_on == 4) vk_close(); forget(); if (ctx) { ID3D11DeviceContext_ClearState(ctx); ID3D11DeviceContext_Flush(ctx); } DROP(ours); DROP(theirs); DROP(ctx1); DROP(ctx); DROP(dev); hw_on = 0; memset(&pic, 0, sizeof pic); memory_map(NULL);
  while ((o = options) != NULL) { options = o->next; free(o->key); free(o->value); free(o); } while ((o = old) != NULL) { old = o->next; free(o->value); free(o); } free(soft); soft = NULL; soft_size = 0;
}
