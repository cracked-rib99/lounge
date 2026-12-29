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
static struct { ID3D11DeviceContextVtbl *table; ID3D11DeviceContext *to; } proxy; static void *table[ROOM];
#define real (who->lpVtbl)
static ID3D11DeviceContext *who; static ID3D11Device *dev; int hud_quiet;
static int watch, flat2d; static ID3D11Resource *open_res, *open_num; static D3D11_MAPPED_SUBRESOURCE open_map;

/* ---- larger textures for what is flat. A texture is known by what is in it: the core uploads it, and a sum over that stays with it. */
struct art { unsigned long long sum; int seen, last, state, w, h, array; ID3D11ShaderResourceView *from, *made; unsigned char *pixels; GLuint name; int ready, look[8]; };      /* state 0: only seen, 1: to be made, 2: being made, 3: there */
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
/* Before a core is loaded: whether to watch it at all; 2: it is Dolphin; 3: it draws with OpenGL. */
OUT void co_watch(int on) { watch = on; }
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
/* ---- the same for a core that draws with OpenGL: the one for the Xbox. It asks for its functions by name, so a few of them are ours. It draws on a thread of its own, hence the lock.
   What is current is kept here for each thread, because asking OpenGL for it at every draw is slow. */
#define NAMES 65536
typedef GLint (APIENTRY *where_t)(GLuint, const char *); typedef void (APIENTRY *one_t)(GLint, GLfloat); typedef void (APIENTRY *ask_t)(GLuint, GLint, GLfloat *);
#define OURS(r, n, a) typedef r (APIENTRY *n##_t) a; static n##_t real_##n;
OURS(void, glTexImage2D, (GLenum, GLint, GLint, GLsizei, GLsizei, GLint, GLenum, GLenum, const void *)) OURS(void, glTexSubImage2D, (GLenum, GLint, GLint, GLint, GLsizei, GLsizei, GLenum, GLenum, const void *))
OURS(void, glDrawArrays, (GLenum, GLint, GLsizei)) OURS(void, glMultiDrawArrays, (GLenum, const GLint *, const GLsizei *, GLsizei)) OURS(void, glDrawElementsBaseVertex, (GLenum, GLsizei, GLenum, const void *, GLint))
OURS(void, glActiveTexture, (GLenum)) OURS(void, glBindTexture, (GLenum, GLuint)) OURS(void, glUseProgram, (GLuint)) OURS(void, glEnable, (GLenum)) OURS(void, glDisable, (GLenum)) OURS(void, glDepthFunc, (GLenum)) OURS(void, glBindVertexArray, (GLuint)) OURS(void, glVertexAttribPointer, (GLuint, GLint, GLenum, GLboolean, GLsizei, const void *)) OURS(void, glClear, (GLbitfield)) OURS(void, glDeleteTextures, (GLsizei, const GLuint *)) OURS(void, glDeleteProgram, (GLuint))
static struct { unsigned long long sum; int w, h; } texs[NAMES]; static struct { int known, art, scale; } progs[NAMES]; static __declspec(thread) struct { int unit, deep, mixed, set; GLenum how; GLuint tex[8], prog; } cur; static char four[64]; static where_t where_is; static one_t set_one; static ask_t ask_one; static int fetched;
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
  struct art *a; int flat = !cur.deep || cur.how == GL_ALWAYS, ready = !flat && cur.mixed && four[cur.set & 63]; unsigned long long sum; GLuint t = cur.tex[0], p = cur.prog, made = 0; int unit = cur.unit; if (!bigger || !t || t >= NAMES || !p || p >= NAMES || !texs[t].sum) return 0;
  if (!progs[p].known) { if (!where_is) { where_is = (where_t)wglGetProcAddress("glGetUniformLocation"); set_one = (one_t)wglGetProcAddress("glUniform1f"); ask_one = (ask_t)wglGetProcAddress("glGetUniformfv"); } if (!where_is || !set_one || !ask_one) return 0; progs[p].art = where_is(p, "texSamp0"); progs[p].scale = where_is(p, "texScale[0]"); progs[p].known = 1; }
  if (progs[p].art < 0) return 0; sum = texs[t].sum; AcquireSRWLockExclusive(&door); if (drawn < DRAWS && !ready) { draws[drawn].sum = sum; draws[drawn++].flat = flat; } flat |= ready;
  if ((a = flat ? find(sum) : known(sum)))
  {
    if (flat && a->last != now) { a->last = now; a->seen++; }
    if (a->state == 3 && a->name && now > a->ready)
    {
      static const GLenum k[9] = { GL_TEXTURE_MIN_FILTER, GL_TEXTURE_MAG_FILTER, GL_TEXTURE_WRAP_S, GL_TEXTURE_WRAP_T, 0x8E42, 0x8E43, 0x8E44, 0x8E45, GL_TEXTURE_BORDER_COLOR }; GLint v[8]; float edge[4]; int i;
      if (unit) real_glActiveTexture(0x84C0); for (i = 0; i < 8; i++) glGetTexParameteriv(GL_TEXTURE_2D, k[i], &v[i]); if (v[2] == 0x812D || v[3] == 0x812D) glGetTexParameterfv(GL_TEXTURE_2D, k[8], edge); if (v[0] >= 0x2700) v[0] = v[0] & 1 ? GL_LINEAR : GL_NEAREST;
      made = a->name; real_glBindTexture(GL_TEXTURE_2D, made); for (i = 0; i < 8; i++) if (!same_param(a, i, v[i])) glTexParameteri(GL_TEXTURE_2D, k[i], v[i]); if (v[2] == 0x812D || v[3] == 0x812D) glTexParameterfv(GL_TEXTURE_2D, k[8], edge); if (unit) real_glActiveTexture(0x84C0 + unit);
    }
    else if (!a->state && a->seen >= PATIENCE && fetched != now)
    {
      int w = texs[t].w, h = texs[t].h; a->state = 2; if (w >= 8 && h >= 8 && w * h <= 1024 * 512) { fetched = now; if (unit) real_glActiveTexture(0x84C0); a->pixels = fetch(w, h); if (unit) real_glActiveTexture(0x84C0 + unit); if (a->pixels) { a->w = w; a->h = h; a->state = 1; } }
    }
  }
  ReleaseSRWLockExclusive(&door); if (!made) return 0; *was = t; *scale = progs[p].scale; if (*scale >= 0) { ask_one(p, *scale, old); set_one(*scale, *old * 4); } return 1;      /* textures counted in pixels are divided by their size, which is four times as much now */
}
static void gl_back(int on, GLuint was, int scale, float old) { if (!on) return; if (cur.unit) real_glActiveTexture(0x84C0); real_glBindTexture(GL_TEXTURE_2D, was); if (cur.unit) real_glActiveTexture(0x84C0 + cur.unit); if (scale >= 0) set_one(scale, old); }
#define DRAWN(call) { GLuint was = 0; int scale = -1; float old = 1; int on = gl_swap(&was, &scale, &old); call; gl_back(on, was, scale, old); }
static void APIENTRY our_glDrawArrays(GLenum m, GLint f, GLsizei n) DRAWN(real_glDrawArrays(m, f, n))
static void APIENTRY our_glMultiDrawArrays(GLenum m, const GLint *f, const GLsizei *n, GLsizei k) DRAWN(real_glMultiDrawArrays(m, f, n, k))
static void APIENTRY our_glDrawElementsBaseVertex(GLenum m, GLsizei n, GLenum t, const void *p, GLint b) DRAWN(real_glDrawElementsBaseVertex(m, n, t, p, b))
static void APIENTRY our_glActiveTexture(GLenum u) { cur.unit = (int)(u - 0x84C0); real_glActiveTexture(u); }
static void APIENTRY our_glBindTexture(GLenum t, GLuint n) { if (t == GL_TEXTURE_2D && cur.unit < 8) cur.tex[cur.unit] = n; real_glBindTexture(t, n); }
static void APIENTRY our_glUseProgram(GLuint p) { cur.prog = p; real_glUseProgram(p); }
static void APIENTRY our_glDepthFunc(GLenum f) { cur.how = f; real_glDepthFunc(f); }
static void APIENTRY our_glBindVertexArray(GLuint a) { cur.set = a; real_glBindVertexArray(a); }
static void APIENTRY our_glVertexAttribPointer(GLuint i, GLint n, GLenum t, GLboolean o, GLsizei s, const void *p) { if (i == 0) four[cur.set & 63] = n == 4 && t == GL_FLOAT; real_glVertexAttribPointer(i, n, t, o, s, p); }
static void APIENTRY our_glEnable(GLenum w) { if (w == GL_DEPTH_TEST) cur.deep = 1; else if (w == GL_BLEND) cur.mixed = 1; real_glEnable(w); }
static void APIENTRY our_glDisable(GLenum w) { if (w == GL_DEPTH_TEST) cur.deep = 0; else if (w == GL_BLEND) cur.mixed = 0; real_glDisable(w); }
/* A game draws one picture in several turns of Lounge or the other way round; that it begins the next one shows when it clears the depths. */
static void APIENTRY our_glClear(GLbitfield b) { if (b & GL_DEPTH_BUFFER_BIT) { AcquireSRWLockExclusive(&door); if (bigger) look_back(); drawn = 0; ReleaseSRWLockExclusive(&door); } real_glClear(b); }
static void APIENTRY our_glDeleteTextures(GLsizei n, const GLuint *t) { int i, k; for (i = 0; i < n; i++) if (t[i] && t[i] < NAMES) { texs[t[i]].sum = 0; for (k = 0; k < 8; k++) if (cur.tex[k] == t[i]) cur.tex[k] = 0; } real_glDeleteTextures(n, t); }
static void APIENTRY our_glDeleteProgram(GLuint p) { if (p < NAMES) progs[p].known = 0; real_glDeleteProgram(p); }
/* Bytes for each point of what is uploaded: colours of 8 bits, or of 4 to 6 in two bytes. 0: something else. */
static int point(GLint in, GLenum f, GLenum k)
{
  if (f != GL_RGBA && f != 0x80E1 && f != GL_RGB) return 0; if (k == 0x8367) return in == GL_RGBA || in == GL_RGBA8 || in == GL_RGB8 ? 4 : 0; return k == 0x8365 || k == 0x8366 || k == 0x8363 ? 2 : 0;
}
static void APIENTRY our_glTexImage2D(GLenum t, GLint l, GLint in, GLsizei w, GLsizei h, GLint b, GLenum f, GLenum k, const void *p)
{
  GLuint n = cur.unit < 8 ? cur.tex[cur.unit] : 0; if (t == GL_TEXTURE_2D && l == 0 && n && n < NAMES)
  { texs[n].sum = 0; int each = p ? point(in, f, k) : 0; if (each) { GLint row = 0; glGetIntegerv(GL_UNPACK_ROW_LENGTH, &row); texs[n].sum = add_up(((unsigned long long)w << 32 | h) ^ (unsigned long long)(f ^ k << 4) << 16, p, (row ? row : w) * each, w * each, h); texs[n].w = w; texs[n].h = h; } }
  real_glTexImage2D(t, l, in, w, h, b, f, k, p);
}
static void APIENTRY our_glTexSubImage2D(GLenum t, GLint l, GLint x, GLint y, GLsizei w, GLsizei h, GLenum f, GLenum k, const void *p) { GLuint n = cur.unit < 8 ? cur.tex[cur.unit] : 0; if (t == GL_TEXTURE_2D && l == 0 && n < NAMES) texs[n].sum = 0; real_glTexSubImage2D(t, l, x, y, w, h, f, k, p); }
/* The core asks for a function: what it gets. */
void *hud_named(const char *name, void *p)
{
  if (watch != 3 || !p) return p;
#define TAKE(n) if (!strcmp(name, #n)) { real_##n = (n##_t)p; return (void *)our_##n; }
  TAKE(glTexImage2D) TAKE(glTexSubImage2D) TAKE(glDrawArrays) TAKE(glMultiDrawArrays) TAKE(glDrawElementsBaseVertex) TAKE(glActiveTexture) TAKE(glBindTexture) TAKE(glUseProgram) TAKE(glEnable) TAKE(glDisable) TAKE(glDepthFunc) TAKE(glBindVertexArray) TAKE(glVertexAttribPointer) TAKE(glClear) TAKE(glDeleteTextures) TAKE(glDeleteProgram) return p;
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
void hud_off(void) { int i; for (i = 0; i < ARTS; i++) clear(&arts[i]); if (watch == 3) { memset(texs, 0, sizeof texs); memset(progs, 0, sizeof progs); dev = NULL; } who = NULL; total = 0; count = bigger = drawn = flat2d = 0; open_res = open_num = NULL; }
void hud_start(void) { hud_quiet = 0; }
void hud_frame(void) { if (watch == 3) { now++; return; } if (watch == 2) drawn = 0; else if (bigger) look_back(); now++; }
