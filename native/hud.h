ID3D11DeviceContext *hud_on(ID3D11Device *d, ID3D11DeviceContext *c);   /* what the core gets instead of this context, to watch what is drawn */
void hud_off(void);
void hud_frame(void);                                   /* a picture is finished */
extern int hud_quiet;                                   /* Lounge itself is drawing */
void hud_start(void);                                   /* the core goes on */
