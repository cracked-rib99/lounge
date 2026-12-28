/* The few parts of the libretro interface that rcheevos looks at. */
#ifndef LOUNGE_LIBRETRO_H
#define LOUNGE_LIBRETRO_H
#include <stddef.h>
#include <stdint.h>
#include <stdbool.h>
#define RETRO_MEMORY_SAVE_RAM 0
#define RETRO_MEMORY_RTC 1
#define RETRO_MEMORY_SYSTEM_RAM 2
#define RETRO_MEMORY_VIDEO_RAM 3
struct retro_memory_descriptor { uint64_t flags; void *ptr; size_t offset, start, select, disconnect, len; const char *addrspace; };
struct retro_memory_map { const struct retro_memory_descriptor *descriptors; unsigned num_descriptors; };
#endif
