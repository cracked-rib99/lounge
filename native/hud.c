/* Watches how a core draws with the graphics card, to tell the flat things in front (menus, meters, text) from the world behind them. The core gets a stand-in for the
   context: a few of its functions are here, all others are three machine instructions that go on to the real one. (Changing the table of the real one does not work: Windows
   writes to it all the time.) */
#define COBJMACROS
#define CINTERFACE
#define _WIN32_WINNT 0x0A00
#include <windows.h>
#include <d3d11_1.h>
#include "hud.h"
#undef OUT
#define OUT __declspec(dllexport)
#define ROOM 160
static struct { ID3D11DeviceContextVtbl *table; ID3D11DeviceContext *to; } proxy; static void *table[ROOM];
#define real (who->lpVtbl)
static ID3D11DeviceContext *who; static ID3D11Device *dev; int hud_quiet;
static int watch, flat2d; static ID3D11Resource *open_res, *open_num; static D3D11_MAPPED_SUBRESOURCE open_map;

/* ---- larger textures for what is flat. A texture is known by what is in it: the core uploads it, and a sum over that stays with it. */
struct art { unsigned long long sum; int seen, last, state, w, h, array; ID3D11ShaderResourceView *from, *made; };      /* state 0: only seen, 1: to be made, 2: being made, 3: there */
#define ARTS 4096
#define MOST (768ll << 20)                             /* bytes of larger textures at a time */
#define PATIENCE 6                                      /* pictures in which it must be seen, so that films are left alone */
static struct art arts[ARTS]; static int bigger, now, count; static long long total; static const GUID tag = { 0x6c0e5a11, 0x52f1, 0x4c1d, { 0x9a, 0x3b, 0x10, 0x55, 0xe4, 0x77, 0x21, 0x0c } };
static long long size_of(struct art *a) { return a->made ? a->w * (long long)a->h * 64 : 0; }     /* four times as wide and high, four bytes each */
static void clear(struct art *a) { total -= size_of(a); if (a->from) ID3D11ShaderResourceView_Release(a->from); if (a->made) ID3D11ShaderResourceView_Release(a->made); memset(a, 0, sizeof *a); }
static struct art *find(unsigned long long sum)
{
  unsigned i = (unsigned)(sum >> 20) % ARTS, n; struct art *old = NULL; for (n = 0; n < 16; n++) { struct art *a = &arts[(i + n) % ARTS]; if (a->sum == sum) return a; if (!a->sum) { old = a; break; } if ((a->state != 2 || !a->from) && (!old || a->last < old->last)) old = a; }
  if (!old) return NULL; clear(old); old->sum = sum; return old;
}
static unsigned long long sum_of(ID3D11Resource *r) { unsigned long long v = 0; UINT n = sizeof v; if (FAILED(ID3D11Resource_GetPrivateData(r, &tag, &n, &v)) || n != sizeof v) v = 0; return v; }
static void note_sum(ID3D11Resource *r, unsigned long long v) { ID3D11Resource_SetPrivateData(r, &tag, v ? sizeof v : 0, v ? &v : NULL); }
static unsigned long long add_up(unsigned long long v, const unsigned char *p, UINT row, UINT wide, UINT high) { UINT x, y; for (y = 0; y < high; y++, p += row) for (x = 0; x + 8 <= wide; x += 8) { v = (v ^ *(const unsigned long long *)(p + x)) * 0x9E3779B97F4A7C15ull; v ^= v >> 29; } return v ? v : 1; }
static void note_copy(ID3D11Resource *r) { if (!hud_quiet && sum_of(r)) note_sum(r, 0); }          /* something else is in it now */
static int plain8(DXGI_FORMAT f) { return f == DXGI_FORMAT_R8G8B8A8_UNORM || f == DXGI_FORMAT_R8G8B8A8_TYPELESS; }
/* Some games draw a part of what is flat with depth after all, such as the map in a radar. So whatever comes after the world counts too: from the first flat draw on that has only a few others behind it. */
#define DRAWS 4096
#define FEW 24
static struct { unsigned long long sum; int flat; } draws[DRAWS]; static int drawn;
static struct art *known(unsigned long long sum) { unsigned i = (unsigned)(sum >> 20) % ARTS, n; for (n = 0; n < 16; n++) if (arts[(i + n) % ARTS].sum == sum) return &arts[(i + n) % ARTS]; return NULL; }
static void look_back(void)
{
  int i, deep = 0, from = drawn; for (i = drawn - 1; i >= 0; i--) { if (draws[i].flat) from = i; else if (++deep > FEW) break; }
  for (i = from; i < drawn; i++) if (!draws[i].flat) { struct art *a = find(draws[i].sum); if (a && a->last != now) { a->last = now; a->seen++; } } drawn = 0;
}
/* The GameCube says itself how it draws: Dolphin hands on the projection of each draw, whose last line is 0 0 0 1 when it is flat and 0 0 -1 0 when it is not. */
#define NUMBERS 4112
#define LINE 176
static void projection(const unsigned char *p) { float v[4]; memcpy(v, p + LINE, sizeof v); if (v[0] == 0 && v[1] == 0) { if (v[2] == 0 && v[3] == 1) flat2d = 1; else if (v[2] == -1 && v[3] == 0) flat2d = 0; } }
/* A larger texture must be seen the way the game's own is: Dolphin's are arrays of one. The network wants it plain. */
static ID3D11ShaderResourceView *seen_as(ID3D11Resource *r, int array)
{
  ID3D11ShaderResourceView *made = NULL; D3D11_SHADER_RESOURCE_VIEW_DESC w; memset(&w, 0, sizeof w); w.Format = DXGI_FORMAT_R8G8B8A8_UNORM; w.ViewDimension = D3D11_SRV_DIMENSION_TEXTURE2D; w.Texture2D.MipLevels = 1;
  if (array) { w.ViewDimension = D3D11_SRV_DIMENSION_TEXTURE2DARRAY; w.Texture2DArray.MostDetailedMip = 0; w.Texture2DArray.MipLevels = 1; w.Texture2DArray.FirstArraySlice = 0; w.Texture2DArray.ArraySize = 1; }
  return FAILED(ID3D11Device_CreateShaderResourceView(dev, r, &w, &made)) ? NULL : made;
}
/* Is this draw flat, and is there a larger picture for it? Then that takes the place of the game's own. */
static ID3D11ShaderResourceView *swap(void)
{
  ID3D11RenderTargetView *rt = NULL; ID3D11DepthStencilView *ds = NULL; ID3D11DepthStencilState *dss = NULL; ID3D11ShaderResourceView *sv = NULL; ID3D11Resource *res = NULL; D3D11_RESOURCE_DIMENSION t; UINT ref; int flat = 1; struct art *a; unsigned long long sum;
  if (!bigger || hud_quiet) return NULL; real->OMGetDepthStencilState(who, &dss, &ref); real->OMGetRenderTargets(who, 1, &rt, &ds); if (ds && dss) { D3D11_DEPTH_STENCIL_DESC d; ID3D11DepthStencilState_GetDesc(dss, &d); flat = !d.DepthEnable; } if (watch == 2) flat = flat2d; if (!rt) flat = 0; if (rt) ID3D11RenderTargetView_Release(rt); if (ds) ID3D11DepthStencilView_Release(ds); if (dss) ID3D11DepthStencilState_Release(dss);
  if (!rt) return NULL; real->PSGetShaderResources(who, 0, 1, &sv); if (!sv) return NULL; ID3D11ShaderResourceView_GetResource(sv, &res); ID3D11Resource_GetType(res, &t); sum = t == D3D11_RESOURCE_DIMENSION_TEXTURE2D ? sum_of(res) : 0;
  if (sum && drawn < DRAWS) { draws[drawn].sum = sum; draws[drawn++].flat = flat; }
  if (sum && (a = flat ? find(sum) : known(sum)))
  {
    if (flat && a->last != now) { a->last = now; a->seen++; }
    if (a->state == 3 && a->made) { ID3D11Resource_Release(res); real->PSSetShaderResources(who, 0, 1, &a->made); return sv; }
    if (!a->state && a->seen >= PATIENCE) { D3D11_TEXTURE2D_DESC d; ID3D11Texture2D_GetDesc((ID3D11Texture2D *)res, &d); if (plain8(d.Format) && !(d.BindFlags & (D3D11_BIND_RENDER_TARGET | D3D11_BIND_DEPTH_STENCIL)) && d.MipLevels == 1 && d.ArraySize == 1 && d.Width >= 8 && d.Height >= 8 && d.Width * d.Height <= 1024 * 512) { a->state = 1; a->w = d.Width; a->h = d.Height; { D3D11_SHADER_RESOURCE_VIEW_DESC v; ID3D11ShaderResourceView_GetDesc(sv, &v); a->array = v.ViewDimension == D3D11_SRV_DIMENSION_TEXTURE2DARRAY; } a->from = seen_as(res, 0); if (!a->from) a->state = 2; } else a->state = 2; }
  }
  ID3D11Resource_Release(res); ID3D11ShaderResourceView_Release(sv); return NULL;
}
static void back(ID3D11ShaderResourceView *sv) { if (sv) { real->PSSetShaderResources(who, 0, 1, &sv); ID3D11ShaderResourceView_Release(sv); } }
/* Before a core is loaded: whether to watch it at all; 2: it is Dolphin. */
OUT void co_watch(int on) { watch = on; }
OUT void co_hud(int on) { int i; on = on && who; if (on && !bigger) for (i = 0; i < ARTS; i++) if (arts[i].state == 2 && arts[i].from) arts[i].state = 1; if (!on) drawn = 0; bigger = on; }      /* what was being made is begun again */
/* The next texture to enlarge, and its larger picture when that is done (none: leave it as it is). */
OUT void *co_hud_next(int *w, int *h, unsigned long long *sum)
{
  int i; struct art *best = NULL; for (i = 0; i < ARTS; i++) if (arts[i].state == 1) { ID3D11Resource *r; unsigned long long v; ID3D11ShaderResourceView_GetResource(arts[i].from, &r); v = sum_of(r); ID3D11Resource_Release(r); if (v != arts[i].sum) { ID3D11ShaderResourceView_Release(arts[i].from); arts[i].from = NULL; arts[i].state = 0; continue; } if (!best || arts[i].last > best->last) best = &arts[i]; }
  if (!best) return NULL; while (total + best->w * (long long)best->h * 64 > MOST) { struct art *old = NULL; for (i = 0; i < ARTS; i++) if (arts[i].made && arts[i].last < now - 120 && (!old || arts[i].last < old->last)) old = &arts[i]; if (!old) return NULL; total -= size_of(old); ID3D11ShaderResourceView_Release(old->made); old->made = NULL; old->state = old->seen = 0; }
  best->state = 2; *w = best->w; *h = best->h; *sum = best->sum; return best->from;
}
OUT void co_hud_done(unsigned long long sum, ID3D11ShaderResourceView *made)
{
  int i; for (i = 0; i < ARTS; i++) if (arts[i].sum == sum && arts[i].state == 2 && arts[i].from)
  {
    struct art *a = &arts[i]; ID3D11Resource *r; int same; ID3D11ShaderResourceView_GetResource(a->from, &r); same = sum_of(r) == sum; ID3D11Resource_Release(r); ID3D11ShaderResourceView_Release(a->from); a->from = NULL;
    if (!same) { a->state = a->seen = 0; return; } if (made) { ID3D11ShaderResourceView_GetResource(made, &r); a->made = seen_as(r, a->array); ID3D11Resource_Release(r); if (!a->made) return; a->state = 3; total += size_of(a); count++; } return;      /* not the same: the core put something else there meanwhile */
  }
}
OUT int co_hud_count(void) { return count; }

static void STDMETHODCALLTYPE draw_indexed(ID3D11DeviceContext *c, UINT n, UINT s, INT b) { ID3D11ShaderResourceView *old = swap(); real->DrawIndexed(who, n, s, b); back(old); }
static void STDMETHODCALLTYPE draw_plain(ID3D11DeviceContext *c, UINT n, UINT s) { ID3D11ShaderResourceView *old = swap(); real->Draw(who, n, s); back(old); }
static void STDMETHODCALLTYPE draw_many(ID3D11DeviceContext *c, UINT n, UINT k, UINT s, INT b, UINT i) { ID3D11ShaderResourceView *old = swap(); real->DrawIndexedInstanced(who, n, k, s, b, i); back(old); }
static void STDMETHODCALLTYPE update(ID3D11DeviceContext *c, ID3D11Resource *r, UINT sub, const D3D11_BOX *box, const void *p, UINT row, UINT depth)
{
  if (!hud_quiet && p) { D3D11_RESOURCE_DIMENSION t; ID3D11Resource_GetType(r, &t); if (t == D3D11_RESOURCE_DIMENSION_TEXTURE2D) { D3D11_TEXTURE2D_DESC d; ID3D11Texture2D_GetDesc((ID3D11Texture2D *)r, &d); if (sub == 0 && plain8(d.Format)) { UINT wide = box ? box->right - box->left : d.Width, h = box ? box->bottom - box->top : d.Height; int all = wide == d.Width && h == d.Height; unsigned long long v = all ? (unsigned long long)wide << 32 | h : sum_of(r) ^ ((unsigned long long)box->left << 32 | box->top) * 31; note_sum(r, add_up(v, p, row, wide * 4, h)); } } }
  real->UpdateSubresource(who, r, sub, box, p, row, depth);
}
static HRESULT STDMETHODCALLTYPE map(ID3D11DeviceContext *c, ID3D11Resource *r, UINT sub, D3D11_MAP kind, UINT flags, D3D11_MAPPED_SUBRESOURCE *m)
{
  { HRESULT e = real->Map(who, r, sub, kind, flags, m); if (!hud_quiet && SUCCEEDED(e) && kind != D3D11_MAP_READ && sub == 0) { D3D11_RESOURCE_DIMENSION t; ID3D11Resource_GetType(r, &t); if (t == D3D11_RESOURCE_DIMENSION_TEXTURE2D) { open_res = r; open_map = *m; } else if (watch == 2 && t == D3D11_RESOURCE_DIMENSION_BUFFER) { D3D11_BUFFER_DESC d; ID3D11Buffer_GetDesc((ID3D11Buffer *)r, &d); if (d.ByteWidth == NUMBERS && (d.BindFlags & D3D11_BIND_CONSTANT_BUFFER)) { open_num = r; open_map = *m; } } } return e; }
}
static void STDMETHODCALLTYPE unmap(ID3D11DeviceContext *c, ID3D11Resource *r, UINT sub)
{
  if (open_num == r) { projection(open_map.pData); open_num = NULL; }
  if (open_res == r && sub == 0) { D3D11_TEXTURE2D_DESC d; ID3D11Texture2D_GetDesc((ID3D11Texture2D *)r, &d); open_res = NULL; if (plain8(d.Format)) note_sum(r, add_up((unsigned long long)d.Width << 32 | d.Height, open_map.pData, open_map.RowPitch, d.Width * 4, d.Height)); }
  real->Unmap(who, r, sub);
}
static void STDMETHODCALLTYPE copy_all(ID3D11DeviceContext *c, ID3D11Resource *to, ID3D11Resource *from) { note_copy(to); real->CopyResource(who, to, from); }
static void STDMETHODCALLTYPE copy_part(ID3D11DeviceContext *c, ID3D11Resource *to, UINT s, UINT x, UINT y, UINT z, ID3D11Resource *from, UINT fs, const D3D11_BOX *box) { note_copy(to); real->CopySubresourceRegion(who, to, s, x, y, z, from, fs, box); }

static HRESULT STDMETHODCALLTYPE query(ID3D11DeviceContext *c, REFIID id, void **to)
{
  HRESULT r = real->QueryInterface(who, id, to); if (SUCCEEDED(r) && *to == (void *)who) *to = c; return r;      /* a newer face of the context is the same object */
}
/* What the core gets instead of the context. */
ID3D11DeviceContext *hud_on(ID3D11Device *d, ID3D11DeviceContext *c)
{
  unsigned char *code; int i; DWORD old; ID3D11DeviceContextVtbl *t = (ID3D11DeviceContextVtbl *)table; who = NULL; if (!watch) return c; dev = d; who = c;
  if (!proxy.table)
  {
    if (!(code = VirtualAlloc(NULL, ROOM * 16, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE))) { who = NULL; return c; } memset(code, 0xCC, ROOM * 16);
    for (i = 0; i < ROOM; i++) { static const unsigned char go[] = { 0x48, 0x8B, 0x49, 0x08, 0x48, 0x8B, 0x01, 0xFF, 0xA0 }; int at = i * 8; memcpy(code + i * 16, go, sizeof go); memcpy(code + i * 16 + sizeof go, &at, 4); table[i] = code + i * 16; }      /* rcx = the real one, rax = its table, jump to the same place there */
    if (!VirtualProtect(code, ROOM * 16, PAGE_EXECUTE_READ, &old)) { who = NULL; return c; } FlushInstructionCache(GetCurrentProcess(), code, ROOM * 16);
    t->QueryInterface = query; t->DrawIndexed = draw_indexed; t->Draw = draw_plain; t->DrawIndexedInstanced = draw_many; t->UpdateSubresource = update; t->Map = map; t->Unmap = unmap; t->CopySubresourceRegion = copy_part; t->CopyResource = copy_all; proxy.table = t;
  }
  proxy.to = c; return (ID3D11DeviceContext *)&proxy;
}
void hud_off(void) { int i; for (i = 0; i < ARTS; i++) clear(&arts[i]); who = NULL; total = 0; count = bigger = drawn = flat2d = 0; open_res = open_num = NULL; }
void hud_start(void) { hud_quiet = 0; }
void hud_frame(void) { if (watch == 2) drawn = 0; else if (bigger) look_back(); now++; }
