ID3D11DeviceContext *hud_on(ID3D11Device *d, ID3D11DeviceContext *c);   /* what the core gets instead of this context, to watch what is drawn */
int hud_asks(void); int hud_own(void);
void *hud_named(const char *name, void *p);             /* the same for a core that asks OpenGL for a function */
void hud_card(ID3D11Device *d);                         /* where its larger textures are made */
void hud_bring(void);                                   /* takes over a texture that is done */
void hud_off(void);
void hud_frame(void);                                   /* a picture is finished */
extern int hud_quiet;                                   /* Lounge itself is drawing */
void hud_start(void);                                   /* the core goes on */
ID3D11Device *hud_device(ID3D11Device *d);
struct swapped { const char *name; void *with; }; extern const struct swapped disc_calls[];      int disc_can(void);      /* disc.c */
