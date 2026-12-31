#ifndef BIOSHOCK_LBF_H
#define BIOSHOCK_LBF_H

#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

/**
 * BioShock 1 LBF archive format (little-endian, sequential entries, no header/footer):
 *   uint8_t  name_len          - Number of UTF-16LE code units in filename, including trailing NUL (1..255).
 *   uint16_t name[name_len]    - UTF-16LE filename, NUL-terminated.
 *   uint32_t data_size         - Byte length of file payload.
 *   uint8_t  data[data_size]   - Raw file payload bytes.
 */

typedef enum {
    LBF_OK = 0,
    LBF_ERR_INVALID_ARG,
    LBF_ERR_IO,
    LBF_ERR_MEMORY,
    LBF_ERR_FORMAT,
    LBF_ERR_NAME_TOO_LONG,
    LBF_ERR_FILE_TOO_LARGE,
    LBF_ERR_UNSAFE_PATH,
    LBF_ERR_EMPTY_INPUT
} lbf_status_t;

typedef struct {
    size_t file_count;
    uint64_t total_data_bytes;
} lbf_stats_t;

typedef struct {
    bool verbose;
    bool quiet;
} lbf_options_t;

/**
 * Return a human-readable description for a status code.
 */
const char *lbf_strerror(lbf_status_t status);

/**
 * List all entries in an .lbf archive to stdout.
 * All paths are UTF-8 encoded.
 */
lbf_status_t lbf_list(const char *lbf_path, const lbf_options_t *opts, lbf_stats_t *out_stats);

/**
 * Unpack all entries from an .lbf archive into output_dir.
 * Creates output_dir if it does not exist.
 * All paths are UTF-8 encoded.
 */
lbf_status_t lbf_unpack(const char *lbf_path, const char *output_dir,
                        const lbf_options_t *opts, lbf_stats_t *out_stats);

/**
 * Pack all regular files in input_dir (non-recursive, sorted deterministically)
 * into output_lbf_path.
 * All paths are UTF-8 encoded.
 */
lbf_status_t lbf_pack(const char *input_dir, const char *output_lbf_path,
                      const lbf_options_t *opts, lbf_stats_t *out_stats);

#ifdef __cplusplus
}
#endif

#endif /* BIOSHOCK_LBF_H */
