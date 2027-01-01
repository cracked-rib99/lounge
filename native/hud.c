/* Watches how a core draws with the graphics card, to tell the flat things in front (menus, meters, text) from the world behind them. The core gets a stand-in for the
   context: a few of its functions are here, all others are three machine instructions that go on to the real one. (Changing the table of the real one does not work: Windows
   writes to it all the time.) */
#define COBJMACROS
#define CINTERFACE
#define _WIN32_WINNT 0x0A00
#include <windows.h>
#include <d3d11_1.h>
#include <GL/gl.h>
#include <stdlib.h>
#include "hud.h"
#undef OUT
#define OUT __declspec(dllexport)
#define ROOM 160
static struct { int unread, format, target, mips, size, draws, flat; } why;
static struct { ID3D11DeviceContextVtbl *table; ID3D11DeviceContext *to; } proxy; static void *table[ROOM];
#define real (who->lpVtbl)
static ID3D11DeviceContext *who; static ID3D11Device *dev; int hud_quiet;
static int watch, flat2d, ready2d, exact; static ID3D11Resource *open_res, *open_num; static D3D11_MAPPED_SUBRESOURCE open_map;

/* ---- larger textures for what is flat. A texture is known by what is in it: the core uploads it, and a sum over that stays with it. */
struct art { unsigned long long sum; int seen, last, state, w, h, array; ID3D11ShaderResourceView *from, *made; unsigned char *pixels; GLuint name; int ready, look[8], grey; };      /* state 0: only seen, 1: to be made, 2: being made, 3: there */
#define ARTS 4096
#define MOST (768ll << 20)                             /* bytes of larger textures at a time */
#define PATIENCE 6                                      /* pictures in which it must be seen, so that films are left alone */
static SRWLOCK door = SRWLOCK_INIT; static struct art arts[ARTS]; static volatile int bigger, now; static int count; static long long total; static const GUID tag = { 0x6c0e5a11, 0x52f1, 0x4c1d, { 0x9a, 0x3b, 0x10, 0x55, 0xe4, 0x77, 0x21, 0x0c } };
static long long size_of(struct art *a) { return a->made || a->name ? a->w * (long long)a->h * 64 : 0; }     /* four times as wide and high, four bytes each */
static void clear(struct art *a) { total -= size_of(a); if (a->from) ID3D11ShaderResourceView_Release(a->from); if (a->made) ID3D11ShaderResourceView_Release(a->made); if (a->name) glDeleteTextures(1, &a->name); free(a->pixels); memset(a, 0, sizeof *a); }
static struct art *find(unsigned long long sum)
{
  unsigned i = (unsigned)(sum >> 20) % ARTS, n; struct art *old = NULL; for (n = 0; n < 16; n++) { struct art *a = &arts[(i + n) % ARTS]; if (a->sum == sum) return a; if (!a->sum) { old = a; break; } if ((a->state != 2 || !a->from) && (!old || a->last < old->last)) old = a; }
  if (!old) return NULL; clear(old); old->sum = sum; return old;
}
#define UNKNOWN 2ull                                    /* instead of a sum: too much came in one picture to add it all up */
#define ENOUGH (32u << 20)                             /* bytes added up in one picture. A film can send the same large texture hundreds of times for one picture; nothing flat to be enlarged does that */
static unsigned added;
/* Direct3D takes a lock each time it is asked for what is kept with a texture, and a game draws thousands of times a picture. So where every new texture comes past here (make_texture), the sums are in a table of Lounge's own.
   A texture that goes needs no word: one that gets its place is new, and starts empty. Should the table ever be too full, Direct3D keeps the rest. */
#define MARKS 32768
#define NEXT_TO 16
static struct { ID3D11Resource *r; unsigned long long v; } marks[MARKS]; static int marked, spilled;
static unsigned mark_at(const void *r) { return (unsigned)(((unsigned long long)(size_t)r >> 4) * 0x9E3779B97F4A7C15ull >> 49); }
static int mark_find(ID3D11Resource *r, int make) { unsigned i = mark_at(r), n; for (n = 0; n < NEXT_TO; n++) { unsigned k = (i + n) % MARKS; if (marks[k].r == r) return k; if (!marks[k].r) { if (make) { marks[k].r = r; marks[k].v = 0; return k; } return -1; } } return -1; }
static unsigned long long mark_of(ID3D11Resource *r) { unsigned long long v = 0; UINT n = sizeof v; if (marked) { int k = mark_find(r, 0); if (k >= 0) return marks[k].v; if (!spilled) return 0; } if (FAILED(ID3D11Resource_GetPrivateData(r, &tag, &n, &v)) || n != sizeof v) v = 0; return v; }
static unsigned long long sum_of(ID3D11Resource *r) { unsigned long long v = mark_of(r); return v == UNKNOWN ? 0 : v; }
static void note_sum(ID3D11Resource *r, unsigned long long v) { if (marked) { int k = mark_find(r, v != 0); if (k >= 0) { marks[k].v = v; return; } if (!v && !spilled) return; spilled = 1; } ID3D11Resource_SetPrivateData(r, &tag, v ? sizeof v : 0, v ? &v : NULL); }
static unsigned long long add_up(unsigned long long v, const unsigned char *p, UINT row, UINT wide, UINT high)
{
  const unsigned long long k = 0x9E3779B97F4A7C15ull; unsigned long long a = v, b = v ^ k, c = v + k, d = ~v; UINT x, y; if (added >= ENOUGH) return UNKNOWN; added += wide * high;
#define ADD(s, at) s = (s ^ *(const unsigned long long *)(p + (at))) * k, s ^= s >> 29
  for (y = 0; y < high; y++, p += row) { for (x = 0; x + 32 <= wide; x += 32) { ADD(a, x); ADD(b, x + 8); ADD(c, x + 16); ADD(d, x + 24); } for (; x + 8 <= wide; x += 8) ADD(a, x); }      /* four sums side by side: the processor does them at the same time */
#undef ADD
  v = a; v = (v ^ b) * k; v ^= v >> 29; v = (v ^ c) * k; v ^= v >> 29; v = (v ^ d) * k; v ^= v >> 29; return v > UNKNOWN ? v : 3;
}
static void note_copy(ID3D11Resource *r) { if (!hud_quiet && mark_of(r)) note_sum(r, 0); }          /* something else is in it now */
static int other8(DXGI_FORMAT f) { return f == DXGI_FORMAT_B8G8R8A8_UNORM || f == DXGI_FORMAT_B8G8R8X8_UNORM ? 4 : f == DXGI_FORMAT_B5G6R5_UNORM || f == DXGI_FORMAT_B5G5R5A1_UNORM || f == DXGI_FORMAT_B4G4R4A4_UNORM ? 2 : 0; }      /* what the PSP core uses besides: bytes for each point */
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
  ID3D11ShaderResourceView *made = NULL; D3D11_SHADER_RESOURCE_VIEW_DESC w; memset(&w, 0, sizeof w); { D3D11_TEXTURE2D_DESC d; ID3D11Texture2D_GetDesc((ID3D11Texture2D *)r, &d); w.Format = other8(d.Format) ? d.Format : DXGI_FORMAT_R8G8B8A8_UNORM; } w.ViewDimension = D3D11_SRV_DIMENSION_TEXTURE2D; w.Texture2D.MipLevels = 1;
  if (array) { w.ViewDimension = D3D11_SRV_DIMENSION_TEXTURE2DARRAY; w.Texture2DArray.MostDetailedMip = 0; w.Texture2DArray.MipLevels = 1; w.Texture2DArray.FirstArraySlice = 0; w.Texture2DArray.ArraySize = 1; }
  return FAILED(ID3D11Device_CreateShaderResourceView(dev, r, &w, &made)) ? NULL : made;
}
/* Many PlayStation 2 games, and all of the Dreamcast, leave the depths on for what is flat. But then all its corners are equally far away, which the world hardly ever is. The corners are where the core has just put them;
   reading there is slow, so only a few are looked at, and an eighth of a picture's draws at a time. */
static struct { UINT n, start; INT base; int indexed; } now_draw; static int turn, looked;
static int level(void)
{
  ID3D11Buffer *vb = NULL, *ib = NULL; UINT stride = 0, off = 0, ioff = 0, i, n = now_draw.n, k = n < 12 ? n : 12, deep = watch == 5 ? 8 : 20, got = 0, each = 0, z = 0; DXGI_FORMAT f; D3D11_MAPPED_SUBRESOURCE m, x; D3D11_BUFFER_DESC d, e; int ok = 0; if (n < 2 || turn++ / 64 % 8 != now % 8) return 0;
  real->IAGetVertexBuffers(who, 0, 1, &vb, &stride, &off); if (vb && (watch == 5 ? stride >= 28 && stride <= 96 : stride == 32)) { ID3D11Buffer_GetDesc(vb, &d); ok = d.Usage == D3D11_USAGE_DYNAMIC; }
  if (ok && now_draw.indexed) { ok = 0; real->IAGetIndexBuffer(who, &ib, &f, &ioff); if (ib) { ID3D11Buffer_GetDesc(ib, &e); each = f == DXGI_FORMAT_R16_UINT ? 2 : 4; ok = e.Usage == D3D11_USAGE_DYNAMIC && SUCCEEDED(real->Map(who, (ID3D11Resource *)ib, 0, D3D11_MAP_WRITE_NO_OVERWRITE, 0, &x)); if (!ok) { ID3D11Buffer_Release(ib); ib = NULL; } } }
  if (ok && SUCCEEDED(real->Map(who, (ID3D11Resource *)vb, 0, D3D11_MAP_WRITE_NO_OVERWRITE, 0, &m)))
  {
    /* Each look costs as much as a thousand sums, so the corners come one at a time, the last one second, and the first that is elsewhere ends it. */
    for (i = 0; i < k && ok; i++)
    {
      UINT j = i == 0 ? 0 : i == 1 ? k - 1 : i - 1, at = now_draw.start + (UINT)((unsigned long long)j * (n - 1) / (k - 1)), v;
      if (each) { UINT p = ioff + at * each; if (p + each > e.ByteWidth) { ok = 0; break; } v = each == 2 ? *(const unsigned short *)((char *)x.pData + p) : *(const UINT *)((char *)x.pData + p); if (v == (each == 2 ? 0xFFFF : 0xFFFFFFFF)) continue; at = v + now_draw.base; }
      { UINT p = off + at * stride + deep; if (p + 4 > d.ByteWidth) { ok = 0; break; } v = *(const UINT *)((char *)m.pData + p); } if (!got++) z = v; else if (v != z) { ok = 0; looked = 1; }
    }
    if (got < 2) ok = 0; real->Unmap(who, (ID3D11Resource *)vb, 0);
  }
  else ok = 0;
  if (ib) { real->Unmap(who, (ID3D11Resource *)ib, 0); ID3D11Buffer_Release(ib); } if (vb) ID3D11Buffer_Release(vb); return ok;
}
/* What the world is drawn with is drawn hundreds of times a picture. Once a texture has been looked at often and never was flat, one look in sixteen is enough; the first flat one brings the rest back. */
#define WORLDS 4096
#define OFTEN 16
static struct { unsigned long long sum; unsigned looks; } worlds[WORLDS];
static int level_for(unsigned long long sum)
{
  unsigned i = (unsigned)(sum ^ sum >> 20 ^ sum >> 40) % WORLDS; int ok; if (worlds[i].sum != sum) { worlds[i].sum = sum; worlds[i].looks = 0; } if (worlds[i].looks >= OFTEN && worlds[i].looks++ % 16) return 0;
  looked = 0; ok = level(); if (ok) worlds[i].looks = 0; else if (looked && worlds[i].looks < OFTEN) worlds[i].looks++; return ok;
}
/* Is this draw flat, and is there a larger picture for it? Then that takes the place of the game's own. */
static ID3D11ShaderResourceView *swap(void)
{
  ID3D11RenderTargetView *rt = NULL; ID3D11DepthStencilView *ds = NULL; ID3D11DepthStencilState *dss = NULL; ID3D11ShaderResourceView *sv = NULL; ID3D11Resource *res = NULL; D3D11_RESOURCE_DIMENSION t; UINT ref; int flat = 1; struct art *a; unsigned long long sum;
  if (!bigger || hud_quiet || exact) return NULL; real->OMGetDepthStencilState(who, &dss, &ref); real->OMGetRenderTargets(who, 1, &rt, &ds); if (ds && dss) { D3D11_DEPTH_STENCIL_DESC d; ID3D11DepthStencilState_GetDesc(dss, &d); flat = !d.DepthEnable; } if (watch == 2) flat = flat2d; if (watch == 4) flat = ready2d || flat2d; if (!rt) flat = 0; if (rt) ID3D11RenderTargetView_Release(rt); if (ds) ID3D11DepthStencilView_Release(ds); if (dss) ID3D11DepthStencilState_Release(dss);
  if (!rt) return NULL; real->PSGetShaderResources(who, 0, 1, &sv); if (!sv) return NULL; ID3D11ShaderResourceView_GetResource(sv, &res); ID3D11Resource_GetType(res, &t); sum = t == D3D11_RESOURCE_DIMENSION_TEXTURE2D ? sum_of(res) : 0;
  if ((watch == 1 || watch == 5) && !flat && sum) { struct art *b = known(sum); if (!b || !b->state) flat = level_for(sum); }
  why.draws++; if (flat) { why.flat++; if (!sum) why.unread++; } if (sum && drawn < DRAWS) { draws[drawn].sum = sum; draws[drawn++].flat = flat; }
  if (sum && (a = flat ? find(sum) : known(sum)))
  {
    if (flat && a->last != now) { a->last = now; a->seen++; }
    if (a->state == 3 && a->made) { ID3D11Resource_Release(res); real->PSSetShaderResources(who, 0, 1, &a->made); return sv; }
    if (!a->state && a->seen >= PATIENCE) { D3D11_TEXTURE2D_DESC d; ID3D11Texture2D_GetDesc((ID3D11Texture2D *)res, &d); if (!plain8(d.Format) && !other8(d.Format)) why.format++; else if (d.BindFlags & (D3D11_BIND_RENDER_TARGET | D3D11_BIND_DEPTH_STENCIL)) why.target++; else if (d.MipLevels != 1 || d.ArraySize != 1) why.mips++; else if (d.Width < 8 || d.Height < 8 || d.Width * d.Height > 1024 * 1024) why.size++; if ((plain8(d.Format) || other8(d.Format)) && !(d.BindFlags & (D3D11_BIND_RENDER_TARGET | D3D11_BIND_DEPTH_STENCIL)) && d.MipLevels == 1 && d.ArraySize == 1 && d.Width >= 8 && d.Height >= 8 && d.Width * d.Height <= 1024 * 1024) { a->state = 1; a->w = d.Width; a->h = d.Height; { D3D11_SHADER_RESOURCE_VIEW_DESC v; ID3D11ShaderResourceView_GetDesc(sv, &v); a->array = v.ViewDimension == D3D11_SRV_DIMENSION_TEXTURE2DARRAY; } a->from = seen_as(res, 0); if (!a->from) a->state = 2; } else a->state = 2; }
  }
  ID3D11Resource_Release(res); ID3D11ShaderResourceView_Release(sv); return NULL;
}
static void back(ID3D11ShaderResourceView *sv) { if (sv) { real->PSSetShaderResources(who, 0, 1, &sv); ID3D11ShaderResourceView_Release(sv); } }
/* Before a core is loaded: whether to watch it at all; 2: it is Dolphin; 3: it draws with OpenGL. */
static int rims = 1; OUT void co_watch(int on, int more) { watch = on; rims = more; }
int hud_own(void) { return !rims; }
int hud_asks(void) { return watch == 3 && !rims; }       /* the core that is built for Lounge, see find_hud in core.c */
OUT void co_hud(int on) { int i; on = on && (who || watch == 3); if (on == bigger) return; AcquireSRWLockExclusive(&door); if (on && !bigger) for (i = 0; i < ARTS; i++) if (arts[i].state == 2 && arts[i].from) arts[i].state = 1; if (!on) drawn = 0; bigger = on; ReleaseSRWLockExclusive(&door); }      /* what was being made is begun again */
/* The next texture to enlarge, and its larger picture when that is done (none: leave it as it is). */
static ID3D11ShaderResourceView *from_pixels(struct art *a); GLuint gl_keep(ID3D11Resource *r, int w, int h);
static void *next_art(int *w, int *h, unsigned long long *sum)
{
  int i; struct art *best = NULL; for (i = 0; i < ARTS; i++) if (arts[i].state == 1) { ID3D11Resource *r; if (!arts[i].from) { arts[i].from = from_pixels(&arts[i]); free(arts[i].pixels); arts[i].pixels = NULL; if (!arts[i].from) { arts[i].state = 2; continue; } } if (watch == 3) { if (!best || arts[i].last > best->last) best = &arts[i]; continue; } unsigned long long v; ID3D11ShaderResourceView_GetResource(arts[i].from, &r); v = sum_of(r); ID3D11Resource_Release(r); if (v != arts[i].sum) { ID3D11ShaderResourceView_Release(arts[i].from); arts[i].from = NULL; arts[i].state = 0; continue; } if (!best || arts[i].last > best->last) best = &arts[i]; }
  if (!best) return NULL; while (total + best->w * (long long)best->h * 64 > MOST) { struct art *old = NULL; for (i = 0; i < ARTS; i++) if ((arts[i].made || arts[i].name) && arts[i].last < now - 120 && (!old || arts[i].last < old->last)) old = &arts[i]; if (!old) return NULL; total -= size_of(old); if (old->made) ID3D11ShaderResourceView_Release(old->made); if (old->name) glDeleteTextures(1, &old->name); old->made = NULL; old->name = 0; old->state = old->seen = 0; }
  best->state = 2; *w = best->w; *h = best->h; *sum = best->sum; return best->from;
}
OUT void *co_hud_next(int *w, int *h, unsigned long long *sum) { void *r; AcquireSRWLockExclusive(&door); r = next_art(w, h, sum); ReleaseSRWLockExclusive(&door); return r; }
static void art_done(unsigned long long sum, ID3D11ShaderResourceView *made)
{
  int i; for (i = 0; i < ARTS; i++) if (arts[i].sum == sum && arts[i].state == 2 && arts[i].from)
  {
    struct art *a = &arts[i]; ID3D11Resource *r; int same; ID3D11ShaderResourceView_GetResource(a->from, &r); same = watch == 3 || sum_of(r) == sum; ID3D11Resource_Release(r); ID3D11ShaderResourceView_Release(a->from); a->from = NULL;
    if (!same) { a->state = a->seen = 0; return; } if (made) { ID3D11ShaderResourceView_GetResource(made, &r); a->made = seen_as(r, a->array); ID3D11Resource_Release(r); if (!a->made) return; a->state = 3; total += size_of(a); count++; } return;      /* not the same: the core put something else there meanwhile */
  }
}
OUT void co_hud_done(unsigned long long sum, ID3D11ShaderResourceView *made) { AcquireSRWLockExclusive(&door); art_done(sum, made); ReleaseSRWLockExclusive(&door); }
OUT int co_hud_count(void) { return count; }
/* For the log: how many flat textures there were in all, and why the others stayed as they are. */
OUT void co_hud_why(int *to) { int i, n = 0; for (i = 0; i < ARTS; i++) if (arts[i].seen) n++; to[0] = n; memcpy(to + 1, &why, sizeof why); }

/* Some games blur what is far away: a copy of the picture at half its size, laid over everything beyond some distance. It is as coarse as on the console, which shows in blocks beside
   a picture drawn four times as fine. Without that one step the distance is as sharp as the rest. Known by: many flat strips, only over what is farther, nothing written to the depth, a source of exactly half the size. */
static volatile int far_plain; OUT void co_far(int plain) { far_plain = plain; }
static int size_view(ID3D11View *v, D3D11_TEXTURE2D_DESC *d) { ID3D11Resource *r = NULL; D3D11_RESOURCE_DIMENSION k; if (!v) return 0; ID3D11View_GetResource(v, &r); ID3D11Resource_GetType(r, &k); if (k == D3D11_RESOURCE_DIMENSION_TEXTURE2D) ID3D11Texture2D_GetDesc((ID3D11Texture2D *)r, d); ID3D11Resource_Release(r); return k == D3D11_RESOURCE_DIMENSION_TEXTURE2D; }
static int far_blur(UINT n)
{
  ID3D11DepthStencilState *z = NULL; D3D11_DEPTH_STENCIL_DESC d; UINT ref; ID3D11BlendState *m = NULL; D3D11_BLEND_DESC b; float f[4]; ID3D11ShaderResourceView *v = NULL; ID3D11RenderTargetView *t = NULL; D3D11_TEXTURE2D_DESC from, to; int same;
  if (!far_plain || hud_quiet || n < 60 || n > 240 || n % 6) return 0;
  real->OMGetDepthStencilState(who, &z, &ref); if (!z) return 0; ID3D11DepthStencilState_GetDesc(z, &d); ID3D11DepthStencilState_Release(z); if (!d.DepthEnable || d.DepthFunc != D3D11_COMPARISON_GREATER || d.DepthWriteMask) return 0;
  real->OMGetBlendState(who, &m, f, &ref); if (!m) return 0; ID3D11BlendState_GetDesc(m, &b); ID3D11BlendState_Release(m); if (!b.RenderTarget[0].BlendEnable) return 0;
  real->PSGetShaderResources(who, 0, 1, &v); real->OMGetRenderTargets(who, 1, &t, NULL); same = size_view((ID3D11View *)v, &from) && size_view((ID3D11View *)t, &to) && from.Width * 2 == to.Width && from.Height * 2 == to.Height;
  if (v) ID3D11ShaderResourceView_Release(v); if (t) ID3D11RenderTargetView_Release(t); return same;
}
/* The picture handed out last (see make_texture). fresh: nothing was drawn into it since; run: how often in a row such a picture got a copy of the same one, and nothing else. */
static struct { ID3D11Texture2D *t; D3D11_TEXTURE2D_DESC d; ID3D11Resource *from; int fresh, run, bound; } twin;
static void twin_none(void) { memset(&twin, 0, sizeof twin); }
static void twin_drawn(UINT n)
{
  ID3D11ShaderResourceView *v = NULL; ID3D11Resource *r = NULL; if (hud_quiet) return; if (!twin.fresh || n != 4) { twin_none(); return; }
  real->PSGetShaderResources(who, 0, 1, &v); if (v) { ID3D11ShaderResourceView_GetResource(v, &r); ID3D11ShaderResourceView_Release(v); } if (!r) { twin_none(); return; }
  ID3D11Resource_Release(r); if (r == twin.from) twin.run++; else { twin.from = r; twin.run = 1; } twin.fresh = 0;
}
static void STDMETHODCALLTYPE set_targets(ID3D11DeviceContext *c, UINT n, ID3D11RenderTargetView *const *t, ID3D11DepthStencilView *z)
{
  if (twin.t && !hud_quiet) { ID3D11Resource *r = NULL; twin.bound = 0; if (n && t && t[0]) { ID3D11RenderTargetView_GetResource(t[0], &r); twin.bound = r == (ID3D11Resource *)twin.t; ID3D11Resource_Release(r); } }
  real->OMSetRenderTargets(who, n, t, z);
}
static unsigned sending; static int sent, drew, drawing; OUT int co_sent(void) { return sent; } OUT int co_drew(void) { return drew; }      /* how much the core sent to its textures for the last picture, in KB */
static void STDMETHODCALLTYPE draw_indexed(ID3D11DeviceContext *c, UINT n, UINT s, INT b) { if (twin.bound) twin_drawn(n + 4); if (far_blur(n)) return; now_draw.n = n; now_draw.start = s; now_draw.base = b; now_draw.indexed = 1; ID3D11ShaderResourceView *old = swap(); drawing++; real->DrawIndexed(who, n, s, b); back(old); }
static void STDMETHODCALLTYPE draw_plain(ID3D11DeviceContext *c, UINT n, UINT s) { if (twin.bound) twin_drawn(n); now_draw.n = n; now_draw.start = s; now_draw.base = 0; now_draw.indexed = 0; ID3D11ShaderResourceView *old = swap(); drawing++; real->Draw(who, n, s); back(old); }
static void STDMETHODCALLTYPE draw_many(ID3D11DeviceContext *c, UINT n, UINT k, UINT s, INT b, UINT i) { now_draw.n = 0; ID3D11ShaderResourceView *old = swap(); real->DrawIndexedInstanced(who, n, k, s, b, i); back(old); }
static void STDMETHODCALLTYPE update(ID3D11DeviceContext *c, ID3D11Resource *r, UINT sub, const D3D11_BOX *box, const void *p, UINT row, UINT depth)
{
  if (p && row && !hud_quiet) sending += row * (box ? box->bottom - box->top : 256);
  if (!hud_quiet && p) { D3D11_RESOURCE_DIMENSION t; ID3D11Resource_GetType(r, &t); if (t == D3D11_RESOURCE_DIMENSION_TEXTURE2D) { D3D11_TEXTURE2D_DESC d; ID3D11Texture2D_GetDesc((ID3D11Texture2D *)r, &d); int each = plain8(d.Format) ? 4 : other8(d.Format); if (sub == 0 && each) { UINT wide = box ? box->right - box->left : d.Width, h = box ? box->bottom - box->top : d.Height; int all = wide == d.Width && h == d.Height; unsigned long long v = all ? (unsigned long long)wide << 32 | h : sum_of(r) ^ ((unsigned long long)box->left << 32 | box->top) * 31; if (each != 4 || !plain8(d.Format)) v ^= (unsigned long long)d.Format << 20; note_sum(r, !all && mark_of(r) == UNKNOWN ? UNKNOWN : add_up(v, p, row, wide * each, h)); } } }
  real->UpdateSubresource(who, r, sub, box, p, row, depth);
}
static HRESULT STDMETHODCALLTYPE map(ID3D11DeviceContext *c, ID3D11Resource *r, UINT sub, D3D11_MAP kind, UINT flags, D3D11_MAPPED_SUBRESOURCE *m)
{
  { HRESULT e = real->Map(who, r, sub, kind, flags, m); if (!hud_quiet && SUCCEEDED(e) && kind != D3D11_MAP_READ && sub == 0) { D3D11_RESOURCE_DIMENSION t; ID3D11Resource_GetType(r, &t); if (t == D3D11_RESOURCE_DIMENSION_TEXTURE2D) { open_res = r; open_map = *m; } else if (watch == 2 && t == D3D11_RESOURCE_DIMENSION_BUFFER) { D3D11_BUFFER_DESC d; ID3D11Buffer_GetDesc((ID3D11Buffer *)r, &d); if (d.ByteWidth == NUMBERS && (d.BindFlags & D3D11_BIND_CONSTANT_BUFFER)) { open_num = r; open_map = *m; } } } return e; }
}
static void STDMETHODCALLTYPE unmap(ID3D11DeviceContext *c, ID3D11Resource *r, UINT sub)
{
  if (open_num == r) { projection(open_map.pData); open_num = NULL; }
  if (open_res == r && sub == 0) { D3D11_TEXTURE2D_DESC d; ID3D11Texture2D_GetDesc((ID3D11Texture2D *)r, &d); open_res = NULL; sending += open_map.RowPitch * d.Height; if (plain8(d.Format)) note_sum(r, add_up((unsigned long long)d.Width << 32 | d.Height, open_map.pData, open_map.RowPitch, d.Width * 4, d.Height)); }
  real->Unmap(who, r, sub);
}
static void STDMETHODCALLTYPE copy_all(ID3D11DeviceContext *c, ID3D11Resource *to, ID3D11Resource *from) { note_copy(to); real->CopyResource(who, to, from); }
static void STDMETHODCALLTYPE copy_part(ID3D11DeviceContext *c, ID3D11Resource *to, UINT s, UINT x, UINT y, UINT z, ID3D11Resource *from, UINT fs, const D3D11_BOX *box) { note_copy(to); real->CopySubresourceRegion(who, to, s, x, y, z, from, fs, box); }

static HRESULT STDMETHODCALLTYPE query(ID3D11DeviceContext *c, REFIID id, void **to)
{
  HRESULT r = real->QueryInterface(who, id, to); if (SUCCEEDED(r) && *to == (void *)who) *to = c; return r;      /* a newer face of the context is the same object */
}
/* The PSP core (PPSSPP). It makes its textures with their contents in them, so its device is a stand-in as well. What a PSP game draws in finished places on the screen comes to the card through
   a layout of its own, with four numbers for a corner instead of three; that is how nearly all games draw what is flat. */
#define KINDS 32
static ID3D11InputLayout *kinds[KINDS]; static int kinds_n; static struct { ID3D11DeviceVtbl *table; ID3D11Device *to; } proxy_dev; static void *table_dev[ROOM]; static ID3D11Device *maker;
/* The PlayStation 2 core throws away large pictures it draws into as soon as it holds many of them, and makes new ones right after. Metal Gear Solid 3 has it make a hundred of 64 MB for every
   picture of a radio call, which leaves two pictures a second. So those are kept here for a moment and handed out again: one that nobody else holds is free.
   Mostly they are not even different: the call bends the screen in a hundred small tiles, and for every tile the core makes the same copy of the whole screen. When that has happened a few times in a
   row, each into a new picture and with nothing else drawn there, the next one gets the picture of the last: what it held is no longer needed, or the same. */
#define SPARES 24
#define ALIKE 4
#define SPARE_MOST (1536ll << 20)
static struct { ID3D11Texture2D *t; D3D11_TEXTURE2D_DESC d; long long size; int last; } spares[SPARES]; static long long spare_total; static int spared;
OUT int co_spared(void) { return spared; }
static int spare_free(int i) { ID3D11Texture2D_AddRef(spares[i].t); return ID3D11Texture2D_Release(spares[i].t) == 1; }
static void spare_drop(int i) { ID3D11Texture2D_Release(spares[i].t); spares[i].t = NULL; spare_total -= spares[i].size; }
static void spare_all(void) { int i; for (i = 0; i < SPARES; i++) if (spares[i].t) spare_drop(i); }
static void spare_old(void) { int i; for (i = 0; i < SPARES; i++) if (spares[i].t) { if (!spare_free(i)) spares[i].last = now; else if (now - spares[i].last > 120) spare_drop(i); } }
static int spare_fits(const D3D11_TEXTURE2D_DESC *d, const D3D11_SUBRESOURCE_DATA *s) { return watch == 1 && !hud_quiet && !s && d->Usage == D3D11_USAGE_DEFAULT && d->BindFlags & (D3D11_BIND_RENDER_TARGET | D3D11_BIND_DEPTH_STENCIL) && d->MipLevels == 1 && d->ArraySize == 1 && d->SampleDesc.Count == 1 && !d->MiscFlags && (long long)d->Width * d->Height >= 2048 * 1024; }
static ID3D11Texture2D *spare_take(const D3D11_TEXTURE2D_DESC *d)
{
  int i; for (i = 0; i < SPARES; i++) if (spares[i].t && !memcmp(&spares[i].d, d, sizeof *d) && spare_free(i)) { spares[i].last = now; spared++; note_sum((ID3D11Resource *)spares[i].t, 0); ID3D11Texture2D_AddRef(spares[i].t); return spares[i].t; } return NULL;
}
static void spare_keep(const D3D11_TEXTURE2D_DESC *d, ID3D11Texture2D *t)
{
  long long size = (long long)d->Width * d->Height * 4; int i, at = -1; for (i = 0; i < SPARES; i++) if (!spares[i].t) at = i; else if (spare_total + size > SPARE_MOST && spare_free(i)) { spare_drop(i); at = i; }
  if (at < 0 || spare_total + size > SPARE_MOST) return; ID3D11Texture2D_AddRef(t); spares[at].t = t; spares[at].d = *d; spares[at].size = size; spares[at].last = now; spare_total += size;
}
static int spare_twin(const D3D11_TEXTURE2D_DESC *d, ID3D11Texture2D **to)
{
  if (!twin.t || twin.fresh || twin.run < ALIKE || memcmp(&twin.d, d, sizeof *d)) return 0; twin.fresh = 1; spared++; ID3D11Texture2D_AddRef(twin.t); *to = twin.t; return 1;
}
static void spare_new(const D3D11_TEXTURE2D_DESC *d, ID3D11Texture2D *t) { if (twin.fresh || memcmp(&twin.d, d, sizeof *d)) { twin.run = 0; twin.from = NULL; } twin.t = t; twin.d = *d; twin.fresh = 1; }
static HRESULT STDMETHODCALLTYPE make_texture(ID3D11Device *c, const D3D11_TEXTURE2D_DESC *d, const D3D11_SUBRESOURCE_DATA *s, ID3D11Texture2D **to)
{
  HRESULT r; int each, fits = to && d && spare_fits(d, s); if (fits && spare_twin(d, to)) return S_OK; if (fits && (*to = spare_take(d))) { spare_new(d, *to); return S_OK; } r = maker->lpVtbl->CreateTexture2D(maker, d, s, to); if (marked && SUCCEEDED(r) && to && *to) note_sum((ID3D11Resource *)*to, 0); if (fits && SUCCEEDED(r)) { spare_keep(d, *to); spare_new(d, *to); }
  if (watch == 4 && SUCCEEDED(r) && to && *to && !hud_quiet && s && s->pSysMem && d->ArraySize == 1 && (each = plain8(d->Format) ? 4 : other8(d->Format))) note_sum((ID3D11Resource *)*to, add_up(((unsigned long long)d->Width << 32 | d->Height) ^ (unsigned long long)d->Format << 20, s->pSysMem, s->SysMemPitch, d->Width * each, d->Height));
  return r;
}
static HRESULT STDMETHODCALLTYPE make_layout(ID3D11Device *c, const D3D11_INPUT_ELEMENT_DESC *l, UINT n, const void *code, SIZE_T size, ID3D11InputLayout **to)
{
  HRESULT r = maker->lpVtbl->CreateInputLayout(maker, l, n, code, size, to); if (SUCCEEDED(r) && to && *to && n && !strcmp(l[0].SemanticName, "POSITION") && l[0].Format == DXGI_FORMAT_R32G32B32A32_FLOAT && kinds_n < KINDS) kinds[kinds_n++] = *to; return r;
}
/* Some shaders do not ask for a place in the picture but for a numbered point of it. In a larger picture that is the wrong point: the PlayStation 2 core reads that way where a game shows
   a part of a picture, and then a corner of it filled the whole box (the windows of Dark Cloud). Those keep the game's own picture. Is there a load from the first texture in this program? */
static int one(const DWORD *p, const DWORD *end, int *kind, DWORD *slot)      /* the length of an operand */
{
  DWORD t = *p; int n = 1, i, dims = t >> 20 & 3; *kind = t >> 12 & 0xFF; *slot = ~0u; if (t >> 31) n++;
  if (*kind == 4) return n + ((t & 3) == 2 ? 4 : 1); for (i = 0; i < dims; i++) { if (t >> (22 + i * 3) & 7 || p + n >= end) return 0; if (!i) *slot = p[n]; n++; } return n;
}
static int by_number(const void *code, SIZE_T size)
{
  const unsigned char *b = code; DWORD i, n; if (!b || size < 36 || memcmp(b, "DXBC", 4)) return 0; n = *(const DWORD *)(b + 28); if (n > 64 || 32 + n * 4 > size) return 0;
  for (i = 0; i < n; i++)
  {
    DWORD at = *(const DWORD *)(b + 32 + i * 4), long_; const DWORD *p, *end; if (at + 16ull > size || (memcmp(b + at, "SHEX", 4) && memcmp(b + at, "SHDR", 4))) continue;
    long_ = *(const DWORD *)(b + at + 4); if (at + 8ull + long_ > size) return 0; p = (const DWORD *)(b + at + 8); end = p + long_ / 4; p += 2;
    while (p < end)
    {
      DWORD op = *p & 0x7FF, len = op == 0x35 ? (p + 1 < end ? p[1] : 0) : *p >> 24 & 0x7F; if (!len || p + len > end) break;
      if (op == 0x2D) { const DWORD *q = p + 1; int k, kind = 0, w; DWORD slot = 0, x = *p; while (x >> 31 && q < end) x = *q++; for (k = 0; k < 3; k++) { if (q >= p + len || !(w = one(q, p + len, &kind, &slot))) return 1; q += w; } if (kind == 7 && !slot) return 1; }
      p += len;
    }
  }
  return 0;
}
static const GUID numbered = { 0x6c0e5a12, 0x52f1, 0x4c1d, { 0x9a, 0x3b, 0x10, 0x55, 0xe4, 0x77, 0x21, 0x0c } };
/* The same for the shaders, which come from several threads: each place is one number, the shader's address and in its lowest bit the answer. */
#define SHADERS 4096
static volatile unsigned long long shaders[SHADERS];
static void shader_is(ID3D11PixelShader *s, int yes) { shaders[mark_at(s) % SHADERS] = (unsigned long long)(size_t)s | (yes != 0); }
static HRESULT STDMETHODCALLTYPE make_shader(ID3D11Device *c, const void *code, SIZE_T size, ID3D11ClassLinkage *l, ID3D11PixelShader **to)
{
  HRESULT r = maker->lpVtbl->CreatePixelShader(maker, code, size, l, to); if (SUCCEEDED(r) && to && *to) { int yes = by_number(code, size) != 0; if (yes) ID3D11PixelShader_SetPrivateData(*to, &numbered, sizeof yes, &yes); shader_is(*to, yes); } return r;
}
static void STDMETHODCALLTYPE set_shader(ID3D11DeviceContext *c, ID3D11PixelShader *s, ID3D11ClassInstance *const *l, UINT n)
{
  if (!hud_quiet) { unsigned long long v = s ? shaders[mark_at(s) % SHADERS] : 0; if (s && (v & ~1ull) != (unsigned long long)(size_t)s) { int yes = 0; UINT size = sizeof yes; yes = SUCCEEDED(ID3D11PixelShader_GetPrivateData(s, &numbered, &size, &yes)) && yes; shader_is(s, yes); v = yes; } exact = (int)(v & 1); } real->PSSetShader(who, s, l, n);
}
static HRESULT STDMETHODCALLTYPE query_dev(ID3D11Device *c, REFIID id, void **to) { HRESULT r = maker->lpVtbl->QueryInterface(maker, id, to); if (SUCCEEDED(r) && *to == (void *)maker) *to = c; return r; }
static void STDMETHODCALLTYPE set_layout(ID3D11DeviceContext *c, ID3D11InputLayout *l) { int i; ready2d = 0; if (watch == 4) for (i = 0; i < kinds_n; i++) if (kinds[i] == l) ready2d = 1; real->IASetInputLayout(who, l); }
static int stubs(void **table) { unsigned char *code; int i; DWORD old; if (!(code = VirtualAlloc(NULL, ROOM * 16, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE))) return 0; memset(code, 0xCC, ROOM * 16);
  for (i = 0; i < ROOM; i++) { static const unsigned char go[] = { 0x48, 0x8B, 0x49, 0x08, 0x48, 0x8B, 0x01, 0xFF, 0xA0 }; int at = i * 8; memcpy(code + i * 16, go, sizeof go); memcpy(code + i * 16 + sizeof go, &at, 4); table[i] = code + i * 16; }      /* rcx = the real one, rax = its table, jump to the same place there */
  if (!VirtualProtect(code, ROOM * 16, PAGE_EXECUTE_READ, &old)) return 0; FlushInstructionCache(GetCurrentProcess(), code, ROOM * 16); return 1; }
ID3D11Device *hud_device(ID3D11Device *d)
{
  ID3D11DeviceVtbl *t = (ID3D11DeviceVtbl *)table_dev; if (watch == 3 || !who) return d; maker = d; kinds_n = ready2d = exact = 0;
  if (!proxy_dev.table) { if (!stubs(table_dev)) return d; t->QueryInterface = query_dev; t->CreateTexture2D = make_texture; t->CreateInputLayout = make_layout; t->CreatePixelShader = make_shader; proxy_dev.table = t; } proxy_dev.to = d; marked = watch == 1; return (ID3D11Device *)&proxy_dev;
}
/* What the core gets instead of the context. */
ID3D11DeviceContext *hud_on(ID3D11Device *d, ID3D11DeviceContext *c)
{
  ID3D11DeviceContextVtbl *t = (ID3D11DeviceContextVtbl *)table; who = NULL; if (!watch) return c; dev = d; who = c;
  if (!proxy.table)
  {
    if (!stubs(table)) { who = NULL; return c; }
    t->IASetInputLayout = set_layout; t->PSSetShader = set_shader; t->QueryInterface = query; t->DrawIndexed = draw_indexed; t->Draw = draw_plain; t->DrawIndexedInstanced = draw_many; t->UpdateSubresource = update; t->Map = map; t->Unmap = unmap; t->CopySubresourceRegion = copy_part; t->CopyResource = copy_all; t->OMSetRenderTargets = set_targets; proxy.table = t;
  }
  proxy.to = c; return (ID3D11DeviceContext *)&proxy;
}
/* ---- the same for a core that draws with OpenGL: the one for the Xbox. It asks for its functions by name, so a few of them are ours. It draws on a thread of its own, hence the lock.
   What is current is kept here for each thread, because asking OpenGL for it at every draw is slow. */
#define NAMES 65536
typedef GLint (APIENTRY *where_t)(GLuint, const char *); typedef void (APIENTRY *one_t)(GLint, GLfloat); typedef void (APIENTRY *ask_t)(GLuint, GLint, GLfloat *);
#define OURS(r, n, a) typedef r (APIENTRY *n##_t) a; static n##_t real_##n;
OURS(void, glTexImage2D, (GLenum, GLint, GLint, GLsizei, GLsizei, GLint, GLenum, GLenum, const void *)) OURS(void, glTexSubImage2D, (GLenum, GLint, GLint, GLint, GLsizei, GLsizei, GLenum, GLenum, const void *))
OURS(void, glDrawArrays, (GLenum, GLint, GLsizei)) OURS(void, glMultiDrawArrays, (GLenum, const GLint *, const GLsizei *, GLsizei)) OURS(void, glDrawElementsBaseVertex, (GLenum, GLsizei, GLenum, const void *, GLint))
/* The core built for Lounge leaves most pictures packed as they are on the disc (DXT), and binds the two halves of a program apart, so what was said about one program goes for the half that draws the points. */
OURS(void, glCompressedTexImage2D, (GLenum, GLint, GLenum, GLsizei, GLsizei, GLint, GLsizei, const void *)) OURS(void, glUseProgramStages, (GLuint, GLbitfield, GLuint)) OURS(void, glBindProgramPipeline, (GLuint))
OURS(void, glActiveTexture, (GLenum)) OURS(void, glBindTexture, (GLenum, GLuint)) OURS(void, glUseProgram, (GLuint)) OURS(void, glEnable, (GLenum)) OURS(void, glDisable, (GLenum)) OURS(void, glDepthFunc, (GLenum)) OURS(void, glViewport, (GLint, GLint, GLsizei, GLsizei)) OURS(void, glBindVertexArray, (GLuint)) OURS(void, glVertexAttribPointer, (GLuint, GLint, GLenum, GLboolean, GLsizei, const void *)) OURS(void, glClear, (GLbitfield)) OURS(void, glDeleteTextures, (GLsizei, const GLuint *)) OURS(void, glDeleteProgram, (GLuint))
static struct { unsigned long long sum; int w, h;  int grey; } texs[NAMES]; static struct { int known, art, scale, sized, size; } progs[NAMES]; static __declspec(thread) struct { int unit, deep, mixed, set; GLenum how; GLuint tex[8], prog, pipe; GLint port[4]; } cur; static GLuint halves[NAMES]; typedef void (APIENTRY *into_t)(GLuint, GLint, GLfloat); static into_t into_one; static char four[64]; static where_t where_is; static one_t set_one; static ask_t ask_one; static int fetched;
static GLuint program(void) { return cur.prog ? cur.prog : cur.pipe < NAMES ? halves[cur.pipe] : 0; }
static void put_one(GLint at, GLfloat v) { if (cur.prog) set_one(at, v); else into_one(program(), at, v); }
static int same_param(struct art *a, int i, GLint v) { if (a->look[i] == v) return 1; a->look[i] = v; return 0; }
/* The game's own texture, as the network wants it. */
static unsigned char *fetch(int w, int h)
{
  GLint old[5], buffer = 0; static const GLenum k[5] = { GL_PACK_ROW_LENGTH, GL_PACK_SKIP_ROWS, GL_PACK_SKIP_PIXELS, GL_PACK_ALIGNMENT, 0x806C }; int i; unsigned char *p; typedef void (APIENTRY *buf_t)(GLenum, GLuint); static buf_t bind; if (!bind) bind = (buf_t)wglGetProcAddress("glBindBuffer"); p = malloc((size_t)w * h * 4); if (!p) return NULL;
  glGetIntegerv(0x88ED, &buffer); if (buffer) bind(0x88EB, 0); for (i = 0; i < 5; i++) { glGetIntegerv(k[i], &old[i]); glPixelStorei(k[i], i == 3 ? 4 : 0); } glGetTexImage(GL_TEXTURE_2D, 0, GL_RGBA, GL_UNSIGNED_BYTE, p); for (i = 0; i < 5; i++) glPixelStorei(k[i], old[i]); if (buffer) bind(0x88EB, buffer); return p;
}
/* Some games (JSRF, True Crime) leave the depths on for text too. But then its corners come as finished places on the screen, with four numbers instead of the three of the world, and are
   mixed with what is behind. Sparks and the like may look the same, so what comes after them is not looked at. */
static int gl_swap(GLuint *was, int *scale, float *old)
{
  struct art *a; int flat = !cur.deep || cur.how == GL_ALWAYS, ready = !flat && cur.mixed && four[cur.set & 63]; unsigned long long sum; GLuint t = cur.tex[0], p = program(), made = 0; int unit = cur.unit; if (!bigger || !t || t >= NAMES || !p || p >= NAMES) return 0; why.draws++; if (flat || ready) { why.flat++; if (!texs[t].sum) why.unread++; } if (!texs[t].sum) return 0;
  if (!progs[p].known) { if (!where_is) { where_is = (where_t)wglGetProcAddress("glGetUniformLocation"); set_one = (one_t)wglGetProcAddress("glUniform1f"); ask_one = (ask_t)wglGetProcAddress("glGetUniformfv"); } into_one = (into_t)wglGetProcAddress("glProgramUniform1f"); if (!where_is || !set_one || !ask_one || !cur.prog && !into_one) return 0; progs[p].art = where_is(p, "texSamp0"); progs[p].scale = where_is(p, "texScale[0]"); progs[p].known = 1; }
  if (progs[p].art < 0) return 0; sum = texs[t].sum; AcquireSRWLockExclusive(&door); if (drawn < DRAWS && !ready) { draws[drawn].sum = sum; draws[drawn++].flat = flat; } flat |= ready;
  if ((a = flat ? find(sum) : known(sum)))
  {
    if (flat && a->last != now) { a->last = now; a->seen++; }
    if (a->state == 3 && a->name && now > a->ready)
    {
      static const GLenum k[9] = { GL_TEXTURE_MIN_FILTER, GL_TEXTURE_MAG_FILTER, GL_TEXTURE_WRAP_S, GL_TEXTURE_WRAP_T, 0x8E42, 0x8E43, 0x8E44, 0x8E45, GL_TEXTURE_BORDER_COLOR }; GLint v[8]; float edge[4]; int i;
      if (unit) real_glActiveTexture(0x84C0); for (i = 0; i < 8; i++) glGetTexParameteriv(GL_TEXTURE_2D, k[i], &v[i]); if (v[2] == 0x812D || v[3] == 0x812D) glGetTexParameterfv(GL_TEXTURE_2D, k[8], edge); if (v[0] >= 0x2700) v[0] = v[0] & 1 ? GL_LINEAR : GL_NEAREST; if (a->grey == 2) for (i = 4; i < 8; i++) if (v[i] == 0x1904) v[i] = GL_ALPHA;      /* there it stands in the fourth place */
      made = a->name; real_glBindTexture(GL_TEXTURE_2D, made); for (i = 0; i < 8; i++) if (!same_param(a, i, v[i])) glTexParameteri(GL_TEXTURE_2D, k[i], v[i]); if (v[2] == 0x812D || v[3] == 0x812D) glTexParameterfv(GL_TEXTURE_2D, k[8], edge); if (unit) real_glActiveTexture(0x84C0 + unit);
    }
    else if (!a->state && a->seen >= PATIENCE && fetched != now)
    {
      int w = texs[t].w, h = texs[t].h; a->state = 2; if (w >= 8 && h >= 8 && w * h <= 1024 * 512) { fetched = now; if (unit) real_glActiveTexture(0x84C0); a->pixels = fetch(w, h); if (unit) real_glActiveTexture(0x84C0 + unit); if (a->pixels) { a->w = w; a->h = h; a->state = 1; a->grey = texs[t].grey; if (a->grey) { int i; unsigned char *q = a->pixels; for (i = 0; i < w * h; i++, q += 4) { if (a->grey == 2) q[3] = q[1]; q[1] = q[2] = q[0]; } } } }
    }
  }
  ReleaseSRWLockExclusive(&door); if (!made) return 0; *was = t; *scale = progs[p].scale; if (*scale >= 0) { ask_one(p, *scale, old); put_one(*scale, *old * 4); } return 1;      /* textures counted in pixels are divided by their size, which is four times as much now */
}
static void gl_back(int on, GLuint was, int scale, float old) { if (!on) return; if (cur.unit) real_glActiveTexture(0x84C0); real_glBindTexture(GL_TEXTURE_2D, was); if (cur.unit) real_glActiveTexture(0x84C0 + cur.unit); if (scale >= 0) put_one(scale, old); }
/* A game of Direct3D's time puts what is flat half a point to the right and down, which the Xbox rounds away. Drawn larger, half a point is a whole one or two, and a picture that a game makes for itself,
   such as the shadow of a person, keeps a rim where the last thing drawn over all of it does not reach. Manhunt stretches that rim over the ground, which turns black. So what is flat in a square picture
   reaches half a point further to the left and up; its other two edges stay. Only the programs made from the game's own have a surfaceSize, which is the size on an Xbox. */
static int gl_reach(void)
{
  static where_t where; static ask_t get; GLuint p = cur.prog; float size[2] = { 0, 0 }; int n, k; GLint *v = cur.port; 
  if (!rims || cur.deep && cur.how != GL_ALWAYS || v[0] || v[1] || v[2] != v[3] || v[2] < 64 || !p || p >= NAMES || !real_glViewport) return 0;
  if (!where) { get = (ask_t)wglGetProcAddress("glGetUniformfv"); where = (where_t)wglGetProcAddress("glGetUniformLocation"); } if (!where || !get) return 0;
  if (!progs[p].sized) { progs[p].size = where(p, "surfaceSize"); progs[p].sized = 1; } if (progs[p].size < 0) return 0; get(p, progs[p].size, size); n = (int)size[0]; if (n < 32 || v[2] % n || (n = v[2] / n) < 2) return 0;
  k = (n + 1) / 2; real_glViewport(-k, -k, v[2] + k, v[3] + k); return 1;
}
#define DRAWN(call) { GLuint was = 0; int scale = -1; float old = 1; int on = gl_swap(&was, &scale, &old), more = gl_reach(); call; if (more) real_glViewport(cur.port[0], cur.port[1], cur.port[2], cur.port[3]); gl_back(on, was, scale, old); }
static void APIENTRY our_glDrawArrays(GLenum m, GLint f, GLsizei n) DRAWN(real_glDrawArrays(m, f, n))
static void APIENTRY our_glMultiDrawArrays(GLenum m, const GLint *f, const GLsizei *n, GLsizei k) DRAWN(real_glMultiDrawArrays(m, f, n, k))
static void APIENTRY our_glDrawElementsBaseVertex(GLenum m, GLsizei n, GLenum t, const void *p, GLint b) DRAWN(real_glDrawElementsBaseVertex(m, n, t, p, b))
static void APIENTRY our_glActiveTexture(GLenum u) { cur.unit = (int)(u - 0x84C0); real_glActiveTexture(u); }
static void APIENTRY our_glBindTexture(GLenum t, GLuint n) { if (t == GL_TEXTURE_2D && cur.unit < 8) cur.tex[cur.unit] = n; real_glBindTexture(t, n); }
static void APIENTRY our_glUseProgram(GLuint p) { cur.prog = p; real_glUseProgram(p); }
static void APIENTRY our_glUseProgramStages(GLuint q, GLbitfield b, GLuint p) { if (b & 2 && q < NAMES) halves[q] = p; real_glUseProgramStages(q, b, p); }
static void APIENTRY our_glBindProgramPipeline(GLuint q) { cur.pipe = q; real_glBindProgramPipeline(q); }
static void APIENTRY our_glViewport(GLint x, GLint y, GLsizei w, GLsizei h) { cur.port[0] = x; cur.port[1] = y; cur.port[2] = w; cur.port[3] = h; real_glViewport(x, y, w, h); }
static void APIENTRY our_glDepthFunc(GLenum f) { cur.how = f; real_glDepthFunc(f); }
static void APIENTRY our_glBindVertexArray(GLuint a) { cur.set = a; real_glBindVertexArray(a); }
static void APIENTRY our_glVertexAttribPointer(GLuint i, GLint n, GLenum t, GLboolean o, GLsizei s, const void *p) { if (i == 0) four[cur.set & 63] = n == 4 && t == GL_FLOAT; real_glVertexAttribPointer(i, n, t, o, s, p); }
static void APIENTRY our_glEnable(GLenum w) { if (w == GL_DEPTH_TEST) cur.deep = 1; else if (w == GL_BLEND) cur.mixed = 1; real_glEnable(w); }
static void APIENTRY our_glDisable(GLenum w) { if (w == GL_DEPTH_TEST) cur.deep = 0; else if (w == GL_BLEND) cur.mixed = 0; real_glDisable(w); }
/* A game draws one picture in several turns of Lounge or the other way round; that it begins the next one shows when it clears the depths. */
static void APIENTRY our_glClear(GLbitfield b) { if (b & GL_DEPTH_BUFFER_BIT) { AcquireSRWLockExclusive(&door); if (bigger) look_back(); drawn = 0; ReleaseSRWLockExclusive(&door); } real_glClear(b); }
static void APIENTRY our_glDeleteTextures(GLsizei n, const GLuint *t) { int i, k; for (i = 0; i < n; i++) if (t[i] && t[i] < NAMES) { texs[t[i]].sum = 0; for (k = 0; k < 8; k++) if (cur.tex[k] == t[i]) cur.tex[k] = 0; } real_glDeleteTextures(n, t); }
static void APIENTRY our_glDeleteProgram(GLuint p) { if (p < NAMES) progs[p].known = progs[p].sized = 0; real_glDeleteProgram(p); }
/* Bytes for each point of what is uploaded: colours of 8 bits, or of 4 to 6 in two bytes, or only grey, or grey and how solid it is. 0: something else. */
static int point(GLint in, GLenum f, GLenum k)
{
  if (k == GL_UNSIGNED_BYTE && (f == GL_RED || f == 0x8227)) return in == 0x8229 && f == GL_RED ? 1 : in == 0x822B && f == 0x8227 ? 2 : 0;
  if (f != GL_RGBA && f != 0x80E1 && f != GL_RGB) return 0; if (k == 0x8367) return in == GL_RGBA || in == GL_RGBA8 || in == GL_RGB8 ? 4 : 0; return k == 0x8365 || k == 0x8366 || k == 0x8363 ? 2 : 0;
}
static void APIENTRY our_glTexImage2D(GLenum t, GLint l, GLint in, GLsizei w, GLsizei h, GLint b, GLenum f, GLenum k, const void *p)
{
  GLuint n = cur.unit < 8 ? cur.tex[cur.unit] : 0; if (t == GL_TEXTURE_2D && l == 0 && n && n < NAMES)
  { texs[n].sum = 0; int each = p && watch == 3 ? point(in, f, k) : 0; if (each) { GLint row = 0; glGetIntegerv(GL_UNPACK_ROW_LENGTH, &row); texs[n].sum = add_up(((unsigned long long)w << 32 | h) ^ (unsigned long long)(f ^ k << 4) << 16, p, (row ? row : w) * each, w * each, h); texs[n].w = w; texs[n].h = h; texs[n].grey = f == GL_RED ? 1 : f == 0x8227 ? 2 : 0; } }
  real_glTexImage2D(t, l, in, w, h, b, f, k, p);
}
static void APIENTRY our_glTexSubImage2D(GLenum t, GLint l, GLint x, GLint y, GLsizei w, GLsizei h, GLenum f, GLenum k, const void *p) { GLuint n = cur.unit < 8 ? cur.tex[cur.unit] : 0; if (t == GL_TEXTURE_2D && l == 0 && n < NAMES) texs[n].sum = 0; real_glTexSubImage2D(t, l, x, y, w, h, f, k, p); }
static void APIENTRY our_glCompressedTexImage2D(GLenum t, GLint l, GLenum in, GLsizei w, GLsizei h, GLint b, GLsizei n, const void *p)
{
  GLuint o = cur.unit < 8 ? cur.tex[cur.unit] : 0; if (t == GL_TEXTURE_2D && l == 0 && o && o < NAMES) { texs[o].sum = 0; if (p && watch == 3 && n > 0) { texs[o].sum = add_up(((unsigned long long)w << 32 | h) ^ (unsigned long long)in << 16, p, n, n, 1); texs[o].w = w; texs[o].h = h; texs[o].grey = 0; } } real_glCompressedTexImage2D(t, l, in, w, h, b, n, p);
}
/* The core asks for a function: what it gets. */
void *hud_named(const char *name, void *p)
{
  if (!p) return p;
#define TAKE(n) if (!strcmp(name, #n)) { real_##n = (n##_t)p; return (void *)our_##n; }
  TAKE(glCompressedTexImage2D) TAKE(glUseProgramStages) TAKE(glBindProgramPipeline) TAKE(glTexImage2D) TAKE(glTexSubImage2D) TAKE(glDrawArrays) TAKE(glMultiDrawArrays) TAKE(glDrawElementsBaseVertex) TAKE(glActiveTexture) TAKE(glBindTexture) TAKE(glUseProgram) TAKE(glEnable) TAKE(glDisable) TAKE(glDepthFunc) TAKE(glViewport) TAKE(glBindVertexArray) TAKE(glVertexAttribPointer) TAKE(glClear) TAKE(glDeleteTextures) TAKE(glDeleteProgram) return p;
}
void hud_card(ID3D11Device *d) { dev = d; }
/* Before a picture of the core, when OpenGL and Direct3D have waited for each other anyway: one larger texture comes over. At any other time that takes 10 ms. */
void hud_bring(void)
{
  int i; if (watch != 3) return; AcquireSRWLockExclusive(&door); for (i = 0; i < ARTS; i++) if (arts[i].state == 3 && arts[i].made) { struct art *a = &arts[i]; ID3D11Resource *r; ID3D11ShaderResourceView_GetResource(a->made, &r); a->name = gl_keep(r, a->w * 4, a->h * 4); ID3D11Resource_Release(r); if (!a->name) { total -= size_of(a); a->state = 2; } ID3D11ShaderResourceView_Release(a->made); a->made = NULL; a->ready = now + 1; memset(a->look, 0, sizeof a->look); break; }
  ReleaseSRWLockExclusive(&door);
}
static ID3D11ShaderResourceView *from_pixels(struct art *a)
{
  D3D11_TEXTURE2D_DESC d; D3D11_SUBRESOURCE_DATA s; ID3D11Texture2D *t = NULL; ID3D11ShaderResourceView *v; memset(&d, 0, sizeof d); d.Width = a->w; d.Height = a->h; d.MipLevels = d.ArraySize = d.SampleDesc.Count = 1; d.Format = DXGI_FORMAT_R8G8B8A8_UNORM; d.Usage = D3D11_USAGE_IMMUTABLE; d.BindFlags = D3D11_BIND_SHADER_RESOURCE;
  s.pSysMem = a->pixels; s.SysMemPitch = a->w * 4; s.SysMemSlicePitch = 0; if (!dev || FAILED(ID3D11Device_CreateTexture2D(dev, &d, &s, &t))) return NULL; v = seen_as((ID3D11Resource *)t, 0); ID3D11Texture2D_Release(t); return v;
}
void hud_off(void) { int i; twin_none(); spare_all(); spared = 0; for (i = 0; i < ARTS; i++) clear(&arts[i]); memset(progs, 0, sizeof progs); if (watch == 3) { memset(texs, 0, sizeof texs); memset(halves, 0, sizeof halves); dev = NULL; } who = NULL; memset(&why, 0, sizeof why); memset(worlds, 0, sizeof worlds); memset(marks, 0, sizeof marks); marked = spilled = 0; memset((void *)shaders, 0, sizeof shaders); total = 0; count = bigger = drawn = flat2d = 0; open_res = open_num = NULL; }
void hud_start(void) { hud_quiet = 0; }
void hud_frame(void) { twin_none(); spare_old(); turn = 0; added = 0; sent = sending >> 10; sending = 0; drew = drawing; drawing = 0; if (watch == 3) { now++; return; } if (watch == 2) drawn = 0; else if (bigger) look_back(); now++; }
