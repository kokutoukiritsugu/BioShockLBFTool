#include "lbf.h"

#include <errno.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#ifdef _WIN32
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <direct.h>
#include <sys/stat.h>
#else
#include <dirent.h>
#include <strings.h>
#include <sys/stat.h>
#include <sys/types.h>
#endif

#define LBF_IO_BUFFER_SIZE (64 * 1024)
#define LBF_MAX_NAME_UNITS 255

const char *lbf_strerror(lbf_status_t status) {
    switch (status) {
        case LBF_OK:                 return "Success";
        case LBF_ERR_INVALID_ARG:    return "Invalid argument";
        case LBF_ERR_IO:             return "I/O error";
        case LBF_ERR_MEMORY:         return "Out of memory";
        case LBF_ERR_FORMAT:         return "Invalid or truncated LBF archive";
        case LBF_ERR_NAME_TOO_LONG:  return "Filename exceeds LBF limit (254 UTF-16 code units)";
        case LBF_ERR_FILE_TOO_LARGE: return "File size exceeds 4 GiB LBF entry limit";
        case LBF_ERR_UNSAFE_PATH:    return "Unsafe entry filename (path traversal detected)";
        case LBF_ERR_EMPTY_INPUT:    return "Input directory contains no files to pack";
        default:                     return "Unknown error";
    }
}

/* ---------- Endian-safe binary helpers ---------- */

static uint16_t read_u16_le(const uint8_t b[2]) {
    return (uint16_t)((uint16_t)b[0] | ((uint16_t)b[1] << 8));
}

static uint32_t read_u32_le(const uint8_t b[4]) {
    return ((uint32_t)b[0]) |
           ((uint32_t)b[1] << 8) |
           ((uint32_t)b[2] << 16) |
           ((uint32_t)b[3] << 24);
}

static void write_u16_le(uint8_t b[2], uint16_t v) {
    b[0] = (uint8_t)(v & 0xFFu);
    b[1] = (uint8_t)((v >> 8) & 0xFFu);
}

static void write_u32_le(uint8_t b[4], uint32_t v) {
    b[0] = (uint8_t)(v & 0xFFu);
    b[1] = (uint8_t)((v >> 8) & 0xFFu);
    b[2] = (uint8_t)((v >> 16) & 0xFFu);
    b[3] = (uint8_t)((v >> 24) & 0xFFu);
}

/* ---------- 64-bit file offset helpers ---------- */

static int64_t lbf_ftell64(FILE *fp) {
#ifdef _WIN32
    return _ftelli64(fp);
#else
    return (int64_t)ftello(fp);
#endif
}

static int lbf_fseek64(FILE *fp, int64_t offset, int origin) {
#ifdef _WIN32
    return _fseeki64(fp, offset, origin);
#else
    return fseeko(fp, (off_t)offset, origin);
#endif
}

static int64_t get_file_size64(FILE *fp) {
    int64_t cur = lbf_ftell64(fp);
    if (cur < 0) return -1;
    if (lbf_fseek64(fp, 0, SEEK_END) != 0) return -1;
    int64_t end = lbf_ftell64(fp);
    if (lbf_fseek64(fp, cur, SEEK_SET) != 0) return -1;
    return end;
}

/* ---------- UTF-8 / UTF-16LE conversion helpers ---------- */

#ifdef _WIN32

static wchar_t *utf8_to_wide(const char *utf8) {
    if (!utf8) return NULL;
    int needed = MultiByteToWideChar(CP_UTF8, 0, utf8, -1, NULL, 0);
    if (needed <= 0) return NULL;
    wchar_t *w = (wchar_t *)malloc((size_t)needed * sizeof(wchar_t));
    if (!w) return NULL;
    if (MultiByteToWideChar(CP_UTF8, 0, utf8, -1, w, needed) <= 0) {
        free(w);
        return NULL;
    }
    return w;
}

static char *wide_to_utf8(const wchar_t *w) {
    if (!w) return NULL;
    int needed = WideCharToMultiByte(CP_UTF8, 0, w, -1, NULL, 0, NULL, NULL);
    if (needed <= 0) return NULL;
    char *u = (char *)malloc((size_t)needed);
    if (!u) return NULL;
    if (WideCharToMultiByte(CP_UTF8, 0, w, -1, u, needed, NULL, NULL) <= 0) {
        free(u);
        return NULL;
    }
    return u;
}

static FILE *lbf_fopen(const char *utf8_path, const char *mode) {
    wchar_t *wpath = utf8_to_wide(utf8_path);
    wchar_t *wmode = utf8_to_wide(mode);
    FILE *fp = NULL;
    if (wpath && wmode) {
        fp = _wfopen(wpath, wmode);
    }
    free(wpath);
    free(wmode);
    return fp;
}

static int lbf_remove(const char *utf8_path) {
    wchar_t *wpath = utf8_to_wide(utf8_path);
    if (!wpath) return -1;
    int rc = _wremove(wpath);
    free(wpath);
    return rc;
}

static bool lbf_mkdir_p(const char *utf8_path) {
    wchar_t *wpath = utf8_to_wide(utf8_path);
    if (!wpath) return false;

    size_t len = wcslen(wpath);
    if (len == 0) {
        free(wpath);
        return false;
    }

    /* Strip trailing slashes */
    while (len > 1 && (wpath[len - 1] == L'\\' || wpath[len - 1] == L'/')) {
        if (len == 3 && wpath[1] == L':') break;
        wpath[--len] = L'\0';
    }

    for (size_t i = 0; i < len; ++i) {
        if (wpath[i] == L'\\' || wpath[i] == L'/') {
            if (i == 0 || (i == 2 && wpath[1] == L':')) continue;
            wchar_t saved = wpath[i];
            wpath[i] = L'\0';
            if (_wmkdir(wpath) != 0 && errno != EEXIST) {
                DWORD attrs = GetFileAttributesW(wpath);
                if (attrs == INVALID_FILE_ATTRIBUTES || !(attrs & FILE_ATTRIBUTE_DIRECTORY)) {
                    free(wpath);
                    return false;
                }
            }
            wpath[i] = saved;
        }
    }

    if (_wmkdir(wpath) != 0 && errno != EEXIST) {
        DWORD attrs = GetFileAttributesW(wpath);
        if (attrs == INVALID_FILE_ATTRIBUTES || !(attrs & FILE_ATTRIBUTE_DIRECTORY)) {
            free(wpath);
            return false;
        }
    }

    free(wpath);
    return true;
}

#else /* POSIX */

static FILE *lbf_fopen(const char *utf8_path, const char *mode) {
    return fopen(utf8_path, mode);
}

static int lbf_remove(const char *utf8_path) {
    return remove(utf8_path);
}

static bool lbf_mkdir_p(const char *utf8_path) {
    if (!utf8_path || !*utf8_path) return false;
    size_t len = strlen(utf8_path);
    char *copy = (char *)malloc(len + 1);
    if (!copy) return false;
    memcpy(copy, utf8_path, len + 1);

    while (len > 1 && copy[len - 1] == '/') {
        copy[--len] = '\0';
    }

    for (size_t i = 1; i < len; ++i) {
        if (copy[i] == '/') {
            copy[i] = '\0';
            if (mkdir(copy, 0755) != 0 && errno != EEXIST) {
                free(copy);
                return false;
            }
            copy[i] = '/';
        }
    }

    if (mkdir(copy, 0755) != 0 && errno != EEXIST) {
        free(copy);
        return false;
    }

    free(copy);
    return true;
}

#endif

/* Portable UTF-16LE (uint16_t array, without requiring NUL) -> UTF-8 */
static char *utf16le_units_to_utf8(const uint16_t *units, size_t unit_count) {
    /* Worst case: 3 UTF-8 bytes per BMP code unit (+1 for NUL) */
    size_t cap = unit_count * 3 + 1;
    char *out = (char *)malloc(cap);
    if (!out) return NULL;

    size_t pos = 0;
    for (size_t i = 0; i < unit_count; ++i) {
        uint32_t cp = units[i];
        if (cp == 0) break;

        if (cp >= 0xD800 && cp <= 0xDBFF && (i + 1) < unit_count) {
            uint32_t low = units[i + 1];
            if (low >= 0xDC00 && low <= 0xDFFF) {
                cp = 0x10000u + (((cp - 0xD800u) << 10) | (low - 0xDC00u));
                ++i;
            }
        }

        if (cp <= 0x7Fu) {
            out[pos++] = (char)cp;
        } else if (cp <= 0x7FFu) {
            out[pos++] = (char)(0xC0u | (cp >> 6));
            out[pos++] = (char)(0x80u | (cp & 0x3Fu));
        } else if (cp <= 0xFFFFu) {
            out[pos++] = (char)(0xE0u | (cp >> 12));
            out[pos++] = (char)(0x80u | ((cp >> 6) & 0x3Fu));
            out[pos++] = (char)(0x80u | (cp & 0x3Fu));
        } else {
            out[pos++] = (char)(0xF0u | (cp >> 18));
            out[pos++] = (char)(0x80u | ((cp >> 12) & 0x3Fu));
            out[pos++] = (char)(0x80u | ((cp >> 6) & 0x3Fu));
            out[pos++] = (char)(0x80u | (cp & 0x3Fu));
        }
    }
    out[pos] = '\0';
    return out;
}

/* Portable UTF-8 -> UTF-16LE code units (including trailing NUL). Returns unit count, or 0 on error. */
static size_t utf8_to_utf16le_units(const char *utf8, uint16_t *out, size_t max_units) {
    size_t count = 0;
    const unsigned char *p = (const unsigned char *)utf8;

    while (*p != '\0') {
        uint32_t cp = 0;
        if (*p < 0x80u) {
            cp = *p++;
        } else if ((*p & 0xE0u) == 0xC0u && (p[1] & 0xC0u) == 0x80u) {
            cp = ((uint32_t)(p[0] & 0x1Fu) << 6) | (uint32_t)(p[1] & 0x3Fu);
            p += 2;
        } else if ((*p & 0xF0u) == 0xE0u && (p[1] & 0xC0u) == 0x80u && (p[2] & 0xC0u) == 0x80u) {
            cp = ((uint32_t)(p[0] & 0x0Fu) << 12) |
                 ((uint32_t)(p[1] & 0x3Fu) << 6) |
                 (uint32_t)(p[2] & 0x3Fu);
            p += 3;
        } else if ((*p & 0xF8u) == 0xF0u && (p[1] & 0xC0u) == 0x80u &&
                   (p[2] & 0xC0u) == 0x80u && (p[3] & 0xC0u) == 0x80u) {
            cp = ((uint32_t)(p[0] & 0x07u) << 18) |
                 ((uint32_t)(p[1] & 0x3Fu) << 12) |
                 ((uint32_t)(p[2] & 0x3Fu) << 6) |
                 (uint32_t)(p[3] & 0x3Fu);
            p += 4;
        } else {
            return 0;
        }

        if (cp <= 0xFFFFu) {
            if (count + 1 >= max_units) return 0; /* reserve 1 for NUL */
            out[count++] = (uint16_t)cp;
        } else {
            if (count + 2 >= max_units) return 0;
            cp -= 0x10000u;
            out[count++] = (uint16_t)(0xD800u + (cp >> 10));
            out[count++] = (uint16_t)(0xDC00u + (cp & 0x3FFu));
        }
    }

    if (count >= max_units) return 0;
    out[count++] = 0; /* trailing NUL */
    return count;
}

/* ---------- Path & security helpers ---------- */

static bool is_safe_entry_name(const char *name) {
    if (!name || name[0] == '\0') return false;
    if (strcmp(name, ".") == 0 || strcmp(name, "..") == 0) return false;
    for (const char *p = name; *p != '\0'; ++p) {
        if (*p == '/' || *p == '\\' || *p == ':') {
            return false;
        }
    }
    return true;
}

static char *join_path(const char *dir, const char *name) {
    size_t dlen = strlen(dir);
    size_t nlen = strlen(name);
    bool has_sep = (dlen > 0 && (dir[dlen - 1] == '/' || dir[dlen - 1] == '\\'));
    size_t total = dlen + (has_sep ? 0 : 1) + nlen + 1;
    char *res = (char *)malloc(total);
    if (!res) return NULL;
    memcpy(res, dir, dlen);
    size_t pos = dlen;
    if (!has_sep) {
#ifdef _WIN32
        res[pos++] = '\\';
#else
        res[pos++] = '/';
#endif
    }
    memcpy(res + pos, name, nlen + 1);
    return res;
}

/* ---------- Archive entry header reader ---------- */

static lbf_status_t read_entry_header(FILE *fp, int64_t file_size,
                                      char **out_name_utf8, uint32_t *out_data_size) {
    uint8_t name_len_byte = 0;
    if (fread(&name_len_byte, 1, 1, fp) != 1) {
        return LBF_ERR_FORMAT;
    }
    if (name_len_byte == 0) {
        return LBF_ERR_FORMAT;
    }

    uint8_t raw_name[LBF_MAX_NAME_UNITS * 2];
    size_t name_bytes = (size_t)name_len_byte * 2;
    if (fread(raw_name, 1, name_bytes, fp) != name_bytes) {
        return LBF_ERR_FORMAT;
    }

    uint16_t units[LBF_MAX_NAME_UNITS];
    for (size_t i = 0; i < (size_t)name_len_byte; ++i) {
        units[i] = read_u16_le(&raw_name[i * 2]);
    }

    char *name_utf8 = utf16le_units_to_utf8(units, (size_t)name_len_byte);
    if (!name_utf8) {
        return LBF_ERR_MEMORY;
    }

    uint8_t size_buf[4];
    if (fread(size_buf, 1, 4, fp) != 4) {
        free(name_utf8);
        return LBF_ERR_FORMAT;
    }
    uint32_t data_size = read_u32_le(size_buf);

    int64_t cur = lbf_ftell64(fp);
    if (cur < 0 || (int64_t)data_size > file_size - cur) {
        free(name_utf8);
        return LBF_ERR_FORMAT;
    }

    *out_name_utf8 = name_utf8;
    *out_data_size = data_size;
    return LBF_OK;
}

/* ---------- Public API: lbf_list ---------- */

lbf_status_t lbf_list(const char *lbf_path, const lbf_options_t *opts, lbf_stats_t *out_stats) {
    if (!lbf_path) return LBF_ERR_INVALID_ARG;

    bool quiet = opts && opts->quiet;
    FILE *fp = lbf_fopen(lbf_path, "rb");
    if (!fp) return LBF_ERR_IO;

    int64_t file_size = get_file_size64(fp);
    if (file_size < 0) {
        fclose(fp);
        return LBF_ERR_IO;
    }

    lbf_stats_t stats = {0, 0};
    lbf_status_t status = LBF_OK;

    if (!quiet) {
        printf("%-5s  %-10s  %-10s  %s\n", "Index", "Offset", "Size", "Filename");
        printf("-----  ----------  ----------  ------------------------------\n");
    }

    while (true) {
        int64_t offset = lbf_ftell64(fp);
        if (offset < 0) {
            status = LBF_ERR_IO;
            break;
        }
        if (offset >= file_size) {
            break;
        }

        char *name = NULL;
        uint32_t data_size = 0;
        status = read_entry_header(fp, file_size, &name, &data_size);
        if (status != LBF_OK) {
            break;
        }

        if (!quiet) {
            printf("%5zu  %10lld  %10u  %s\n",
                   stats.file_count + 1,
                   (long long)offset,
                   data_size,
                   name);
        }

        free(name);

        if (lbf_fseek64(fp, (int64_t)data_size, SEEK_CUR) != 0) {
            status = LBF_ERR_IO;
            break;
        }

        stats.file_count++;
        stats.total_data_bytes += data_size;
    }

    fclose(fp);

    if (status == LBF_OK) {
        if (!quiet) {
            printf("-----  ----------  ----------  ------------------------------\n");
            printf("Total: %zu file(s), %llu data byte(s), %lld archive byte(s)\n",
                   stats.file_count,
                   (unsigned long long)stats.total_data_bytes,
                   (long long)file_size);
        }
        if (out_stats) *out_stats = stats;
    }

    return status;
}

/* ---------- Public API: lbf_unpack ---------- */

lbf_status_t lbf_unpack(const char *lbf_path, const char *output_dir,
                        const lbf_options_t *opts, lbf_stats_t *out_stats) {
    if (!lbf_path || !output_dir) return LBF_ERR_INVALID_ARG;

    bool verbose = opts && opts->verbose;
    bool quiet = opts && opts->quiet;

    FILE *fp = lbf_fopen(lbf_path, "rb");
    if (!fp) return LBF_ERR_IO;

    int64_t file_size = get_file_size64(fp);
    if (file_size < 0) {
        fclose(fp);
        return LBF_ERR_IO;
    }

    if (!lbf_mkdir_p(output_dir)) {
        fclose(fp);
        return LBF_ERR_IO;
    }

    uint8_t *io_buf = (uint8_t *)malloc(LBF_IO_BUFFER_SIZE);
    if (!io_buf) {
        fclose(fp);
        return LBF_ERR_MEMORY;
    }

    lbf_stats_t stats = {0, 0};
    lbf_status_t status = LBF_OK;

    while (true) {
        int64_t offset = lbf_ftell64(fp);
        if (offset < 0) {
            status = LBF_ERR_IO;
            break;
        }
        if (offset >= file_size) {
            break;
        }

        char *name = NULL;
        uint32_t data_size = 0;
        status = read_entry_header(fp, file_size, &name, &data_size);
        if (status != LBF_OK) {
            break;
        }

        if (!is_safe_entry_name(name)) {
            free(name);
            status = LBF_ERR_UNSAFE_PATH;
            break;
        }

        char *out_path = join_path(output_dir, name);
        if (!out_path) {
            free(name);
            status = LBF_ERR_MEMORY;
            break;
        }

        FILE *out = lbf_fopen(out_path, "wb");
        if (!out) {
            free(out_path);
            free(name);
            status = LBF_ERR_IO;
            break;
        }

        uint32_t remaining = data_size;
        while (remaining > 0) {
            size_t chunk = remaining < LBF_IO_BUFFER_SIZE ? (size_t)remaining : LBF_IO_BUFFER_SIZE;
            if (fread(io_buf, 1, chunk, fp) != chunk) {
                status = LBF_ERR_FORMAT;
                break;
            }
            if (fwrite(io_buf, 1, chunk, out) != chunk) {
                status = LBF_ERR_IO;
                break;
            }
            remaining -= (uint32_t)chunk;
        }

        if (fclose(out) != 0 && status == LBF_OK) {
            status = LBF_ERR_IO;
        }

        if (status != LBF_OK) {
            free(out_path);
            free(name);
            break;
        }

        stats.file_count++;
        stats.total_data_bytes += data_size;

        if (verbose && !quiet) {
            printf("[%zu] %s (%u bytes)\n", stats.file_count, out_path, data_size);
        }

        free(out_path);
        free(name);
    }

    free(io_buf);
    fclose(fp);

    if (status == LBF_OK && out_stats) {
        *out_stats = stats;
    }

    return status;
}

/* ---------- Directory listing & sorting for lbf_pack ---------- */

typedef struct {
    char **items;
    size_t count;
    size_t capacity;
} str_list_t;

static void str_list_free(str_list_t *list) {
    if (!list) return;
    for (size_t i = 0; i < list->count; ++i) {
        free(list->items[i]);
    }
    free(list->items);
    list->items = NULL;
    list->count = 0;
    list->capacity = 0;
}

static bool str_list_push(str_list_t *list, char *str) {
    if (list->count == list->capacity) {
        size_t new_cap = list->capacity == 0 ? 64 : list->capacity * 2;
        char **new_items = (char **)realloc(list->items, new_cap * sizeof(char *));
        if (!new_items) return false;
        list->items = new_items;
        list->capacity = new_cap;
    }
    list->items[list->count++] = str;
    return true;
}

static int compare_filenames(const void *a, const void *b) {
    const char *sa = *(const char *const *)a;
    const char *sb = *(const char *const *)b;
#ifdef _WIN32
    int cmp = _stricmp(sa, sb);
#else
    int cmp = strcasecmp(sa, sb);
#endif
    if (cmp != 0) return cmp;
    return strcmp(sa, sb);
}

static lbf_status_t collect_directory_files(const char *dir_path, str_list_t *out_list) {
#ifdef _WIN32
    char *pattern = join_path(dir_path, "*");
    if (!pattern) return LBF_ERR_MEMORY;
    wchar_t *wpattern = utf8_to_wide(pattern);
    free(pattern);
    if (!wpattern) return LBF_ERR_MEMORY;

    WIN32_FIND_DATAW ffd;
    HANDLE hFind = FindFirstFileW(wpattern, &ffd);
    free(wpattern);
    if (hFind == INVALID_HANDLE_VALUE) {
        return LBF_ERR_IO;
    }

    lbf_status_t status = LBF_OK;
    do {
        if (ffd.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) {
            continue;
        }
        char *utf8_name = wide_to_utf8(ffd.cFileName);
        if (!utf8_name) {
            status = LBF_ERR_MEMORY;
            break;
        }
        if (!str_list_push(out_list, utf8_name)) {
            free(utf8_name);
            status = LBF_ERR_MEMORY;
            break;
        }
    } while (FindNextFileW(hFind, &ffd));

    FindClose(hFind);
    return status;
#else
    DIR *dir = opendir(dir_path);
    if (!dir) return LBF_ERR_IO;

    lbf_status_t status = LBF_OK;
    struct dirent *ent;
    while ((ent = readdir(dir)) != NULL) {
        if (strcmp(ent->d_name, ".") == 0 || strcmp(ent->d_name, "..") == 0) {
            continue;
        }
        char *full = join_path(dir_path, ent->d_name);
        if (!full) {
            status = LBF_ERR_MEMORY;
            break;
        }
        struct stat st;
        int rc = stat(full, &st);
        free(full);
        if (rc != 0 || !S_ISREG(st.st_mode)) {
            continue;
        }
        size_t nlen = strlen(ent->d_name);
        char *copy = (char *)malloc(nlen + 1);
        if (!copy) {
            status = LBF_ERR_MEMORY;
            break;
        }
        memcpy(copy, ent->d_name, nlen + 1);
        if (!str_list_push(out_list, copy)) {
            free(copy);
            status = LBF_ERR_MEMORY;
            break;
        }
    }

    closedir(dir);
    return status;
#endif
}

/* ---------- Public API: lbf_pack ---------- */

lbf_status_t lbf_pack(const char *input_dir, const char *output_lbf_path,
                      const lbf_options_t *opts, lbf_stats_t *out_stats) {
    if (!input_dir || !output_lbf_path) return LBF_ERR_INVALID_ARG;

    bool verbose = opts && opts->verbose;
    bool quiet = opts && opts->quiet;

    str_list_t files = {0};
    lbf_status_t status = collect_directory_files(input_dir, &files);
    if (status != LBF_OK) {
        str_list_free(&files);
        return status;
    }

    if (files.count == 0) {
        str_list_free(&files);
        return LBF_ERR_EMPTY_INPUT;
    }

    qsort(files.items, files.count, sizeof(char *), compare_filenames);

    FILE *out = lbf_fopen(output_lbf_path, "wb");
    if (!out) {
        str_list_free(&files);
        return LBF_ERR_IO;
    }

    uint8_t *io_buf = (uint8_t *)malloc(LBF_IO_BUFFER_SIZE);
    if (!io_buf) {
        fclose(out);
        lbf_remove(output_lbf_path);
        str_list_free(&files);
        return LBF_ERR_MEMORY;
    }

    lbf_stats_t stats = {0, 0};

    for (size_t i = 0; i < files.count; ++i) {
        const char *name = files.items[i];

        uint16_t units[LBF_MAX_NAME_UNITS];
        size_t unit_count = utf8_to_utf16le_units(name, units, LBF_MAX_NAME_UNITS);
        if (unit_count == 0 || unit_count > LBF_MAX_NAME_UNITS) {
            status = LBF_ERR_NAME_TOO_LONG;
            break;
        }

        char *in_path = join_path(input_dir, name);
        if (!in_path) {
            status = LBF_ERR_MEMORY;
            break;
        }

        FILE *in = lbf_fopen(in_path, "rb");
        if (!in) {
            free(in_path);
            status = LBF_ERR_IO;
            break;
        }

        int64_t fsize = get_file_size64(in);
        if (fsize < 0) {
            fclose(in);
            free(in_path);
            status = LBF_ERR_IO;
            break;
        }
        if ((uint64_t)fsize > UINT32_MAX) {
            fclose(in);
            free(in_path);
            status = LBF_ERR_FILE_TOO_LARGE;
            break;
        }

        uint32_t data_size = (uint32_t)fsize;

        /* Write name_len (1 byte) */
        uint8_t name_len_byte = (uint8_t)unit_count;
        if (fwrite(&name_len_byte, 1, 1, out) != 1) {
            fclose(in);
            free(in_path);
            status = LBF_ERR_IO;
            break;
        }

        /* Write UTF-16LE filename (including trailing NUL) */
        uint8_t raw_name[LBF_MAX_NAME_UNITS * 2];
        for (size_t u = 0; u < unit_count; ++u) {
            write_u16_le(&raw_name[u * 2], units[u]);
        }
        if (fwrite(raw_name, 1, unit_count * 2, out) != unit_count * 2) {
            fclose(in);
            free(in_path);
            status = LBF_ERR_IO;
            break;
        }

        /* Write data_size (4 bytes, little-endian) */
        uint8_t size_buf[4];
        write_u32_le(size_buf, data_size);
        if (fwrite(size_buf, 1, 4, out) != 4) {
            fclose(in);
            free(in_path);
            status = LBF_ERR_IO;
            break;
        }

        /* Stream payload */
        uint32_t remaining = data_size;
        while (remaining > 0) {
            size_t chunk = remaining < LBF_IO_BUFFER_SIZE ? (size_t)remaining : LBF_IO_BUFFER_SIZE;
            if (fread(io_buf, 1, chunk, in) != chunk) {
                status = LBF_ERR_IO;
                break;
            }
            if (fwrite(io_buf, 1, chunk, out) != chunk) {
                status = LBF_ERR_IO;
                break;
            }
            remaining -= (uint32_t)chunk;
        }

        fclose(in);
        free(in_path);

        if (status != LBF_OK) {
            break;
        }

        stats.file_count++;
        stats.total_data_bytes += data_size;

        if (verbose && !quiet) {
            printf("[%zu] %s (%u bytes)\n", stats.file_count, name, data_size);
        }
    }

    free(io_buf);
    if (fclose(out) != 0 && status == LBF_OK) {
        status = LBF_ERR_IO;
    }

    if (status != LBF_OK) {
        lbf_remove(output_lbf_path);
    } else if (out_stats) {
        *out_stats = stats;
    }

    str_list_free(&files);
    return status;
}
