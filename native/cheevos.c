/* Between Lounge and rcheevos, the library of RetroAchievements: a few plain calls, all made from the thread that runs the game.
   Lounge does the talking to the server and hands the answers back with ch_answer. */
#include "rc_client.h"
#include "rc_consoles.h"
#include "rc_hash.h"
#include "rcheevos/src/rc_libretro.h"
#include <stdlib.h>
#include <string.h>
#include <stdio.h>
#define OUT __declspec(dllexport)

typedef void (*web_fn)(const char *url, const char *post, const char *type, void *ticket);
/* kind: the event numbers of rcheevos, and 100 signed in (a user, b token), 101 not signed in (a why), 102 game known (a title, id, n unlocked, m all), 103 no achievements (a why) */
typedef void (*tell_fn)(int kind, unsigned id, const char *a, const char *b, const char *badge, int n, int m);
typedef void (*row_fn)(unsigned id, const char *title, const char *text, const char *badge, int points, int unlocked, long long when, const char *progress, float percent, int unsupported);
typedef void (*log_fn)(const char *s);
struct ticket { rc_client_server_callback_t done; void *data; };

static rc_client_t *client; static web_fn web; static tell_fn tell; static log_fn say; static rc_libretro_memory_regions_t memory; static int mapped;
static void *(*mem_data)(unsigned); static size_t (*mem_size)(unsigned);

static uint32_t RC_CCONV peek(uint32_t at, uint8_t *to, uint32_t n, rc_client_t *c) { (void)c; return mapped ? rc_libretro_memory_read(&memory, at, to, n) : 0; }
static void RC_CCONV call(const rc_api_request_t *r, rc_client_server_callback_t done, void *data, rc_client_t *c)
{
  struct ticket *t = (struct ticket *)malloc(sizeof *t); (void)c; if (!t) return; t->done = done; t->data = data; web(r->url, r->post_data, r->content_type, t);
}
static void RC_CCONV event(const rc_client_event_t *e, rc_client_t *c)
{
  (void)c;
  if (e->achievement) tell(e->type, e->achievement->id, e->achievement->title, e->type >= 7 && e->type <= 9 ? e->achievement->measured_progress : e->achievement->description, e->achievement->badge_name, (int)e->achievement->points, 0);
  else if (e->server_error) tell(e->type, e->server_error->related_id, e->server_error->error_message, e->server_error->api, "", 0, 0);
  else if (e->leaderboard) tell(e->type, e->leaderboard->id, e->leaderboard->title, e->leaderboard->tracker_value, "", 0, 0);
  else tell(e->type, 0, "", "", "", 0, 0);
}
static void RC_CCONV logged(const char *s, const rc_client_t *c) { (void)c; say(s); }
static void RC_CCONV core_memory(uint32_t id, rc_libretro_core_memory_info_t *i) { i->data = (uint8_t *)mem_data(id); i->size = i->data ? mem_size(id) : 0; }
static void RC_CCONV signedin(int r, const char *why, rc_client_t *c, void *u)
{
  const rc_client_user_t *me = rc_client_get_user_info(c); (void)u;
  if (r == RC_OK && me) tell(100, 0, me->username, me->token, "", (int)me->score_softcore, (int)me->score); else tell(101, (unsigned)-r, why ? why : "", "", "", 0, 0);
}
static void RC_CCONV loaded(int r, const char *why, rc_client_t *c, void *u)
{
  const rc_client_game_t *g = rc_client_get_game_info(c); rc_client_user_game_summary_t s; (void)u;
  if (r != RC_OK || !g || !g->id) { tell(103, (unsigned)-r, why ? why : "", "", "", 0, 0); return; }
  memset(&s, 0, sizeof s); rc_client_get_user_game_summary(c, &s); tell(102, g->id, g->title, g->hash, g->badge_name, (int)s.num_unlocked_achievements, (int)s.num_core_achievements);
}

OUT int ch_open(web_fn w, tell_fn t, log_fn l, const char *host, const rc_hash_filereader_t *files)
{
  rc_hash_callbacks_t h; if (client) return 0; web = w; tell = t; say = l; mapped = 0; client = rc_client_create(peek, call); if (!client) return 0;
  rc_client_set_hardcore_enabled(client, 0); rc_client_set_event_handler(client, event); rc_client_enable_logging(client, RC_CLIENT_LOG_LEVEL_WARN, logged); if (host && *host) rc_client_set_host(client, host);
  if (files) { memset(&h, 0, sizeof h); h.filereader = *files; rc_hash_get_default_cdreader(&h.cdreader); rc_client_set_hash_callbacks(client, &h); }
  return 1;
}
OUT void ch_close(void) { if (client) rc_client_destroy(client); client = NULL; if (mapped) rc_libretro_memory_destroy(&memory); mapped = 0; }
OUT int ch_agent(char *to, int n) { return client ? (int)rc_client_get_user_agent_clause(client, to, n) : 0; }
OUT void ch_password(const char *user, const char *word) { if (client) rc_client_begin_login_with_password(client, user, word, signedin, NULL); }
OUT void ch_token(const char *user, const char *token) { if (client) rc_client_begin_login_with_token(client, user, token, signedin, NULL); }
OUT void ch_answer(struct ticket *t, const char *body, size_t n, int status)
{
  rc_api_server_response_t r; memset(&r, 0, sizeof r); r.body = body; r.body_length = n; r.http_status_code = status; if (client) t->done(&r, t->data); free(t);
}
OUT void ch_game(unsigned console, const char *path, const unsigned char *data, size_t n) { if (client) rc_client_begin_identify_and_load_game(client, console, path, data, n, loaded, NULL); }
/* May be called again: some consoles have no memory before their first frame. */
OUT int ch_memory(const struct retro_memory_map *map, void *(*data)(unsigned), size_t (*size)(unsigned), unsigned console)
{
  if (mapped) rc_libretro_memory_destroy(&memory); mapped = 0; mem_data = data; mem_size = size; if (rc_libretro_memory_init(&memory, map, core_memory, console)) mapped = 1; return mapped ? (int)memory.total_size : 0;
}
OUT int ch_peek(unsigned at, unsigned char *to, unsigned n) { return (int)peek(at, to, n, NULL); }
OUT void ch_frame(void) { if (client) rc_client_do_frame(client); }
OUT void ch_idle(void) { if (client) rc_client_idle(client); }
OUT void ch_reset(void) { if (client) rc_client_reset(client); }
OUT int ch_state_size(void) { return client ? (int)rc_client_progress_size(client) : 0; }
OUT int ch_state_get(unsigned char *b, size_t n) { return client && rc_client_serialize_progress_sized(client, b, n) == RC_OK; }
/* b may be null: the state has none, so every count starts anew. */
OUT int ch_state_set(const unsigned char *b, size_t n) { return client && rc_client_deserialize_progress_sized(client, b, n) == RC_OK; }
OUT int ch_rich(char *to, int n) { return client && rc_client_has_rich_presence(client) ? (int)rc_client_get_rich_presence_message(client, to, n) : 0; }
OUT void ch_list(row_fn row)
{
  rc_client_achievement_list_t *l; uint32_t i, j; if (!client) return; l = rc_client_create_achievement_list(client, RC_CLIENT_ACHIEVEMENT_CATEGORY_CORE, RC_CLIENT_ACHIEVEMENT_LIST_GROUPING_LOCK_STATE); if (!l) return;
  for (i = 0; i < l->num_buckets; i++) for (j = 0; j < l->buckets[i].num_achievements; j++) { const rc_client_achievement_t *a = l->buckets[i].achievements[j]; row(a->id, a->title, a->description, a->badge_name, (int)a->points, a->unlocked != 0, (long long)a->unlock_time, a->measured_progress, a->measured_percent, l->buckets[i].bucket_type == RC_CLIENT_ACHIEVEMENT_BUCKET_UNSUPPORTED); }
  rc_client_destroy_achievement_list(l);
}
OUT int ch_hash(char hash[33], unsigned console, const char *path, const rc_hash_filereader_t *files)
{
  rc_hash_iterator_t it; int ok; rc_hash_initialize_iterator(&it, path, NULL, 0); if (files) it.callbacks.filereader = *files; ok = rc_hash_generate(hash, console, &it); rc_hash_destroy_iterator(&it); return ok;
}
