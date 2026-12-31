#include "lbf.h"

#include <ctype.h>
#include <stdbool.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#ifdef _WIN32
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <shellapi.h>
#else
#include <sys/stat.h>
#endif

static void print_usage(const char *prog) {
    printf("BioShock LBF Packer & Unpacker\n\n");
    printf("Usage:\n");
    printf("  %s unpack <input.lbf> [output_dir]   Unpack an .lbf archive\n", prog);
    printf("  %s pack   <input_dir> [output.lbf]   Pack a directory into an .lbf archive\n", prog);
    printf("  %s list   <input.lbf>                List entries inside an .lbf archive\n", prog);
    printf("  %s <path>                            Auto mode (file -> unpack, folder -> pack)\n\n", prog);
    printf("Aliases:\n");
    printf("  unpack: u, x, -u\n");
    printf("  pack:   p, c, -p\n");
    printf("  list:   l, ls, -l\n\n");
    printf("Options:\n");
    printf("  -v, --verbose    Print each file while packing/unpacking\n");
    printf("  -q, --quiet      Suppress non-error output\n");
    printf("  -h, --help       Show this help message\n");
}

static bool has_lbf_extension(const char *path) {
    size_t len = strlen(path);
    if (len < 4) return false;
    const char *ext = path + len - 4;
    return ext[0] == '.' &&
           tolower((unsigned char)ext[1]) == 'l' &&
           tolower((unsigned char)ext[2]) == 'b' &&
           tolower((unsigned char)ext[3]) == 'f';
}

static char *strip_trailing_slashes(const char *path) {
    size_t len = strlen(path);
    while (len > 1 && (path[len - 1] == '/' || path[len - 1] == '\\')) {
        if (len == 3 && path[1] == ':') break;
        --len;
    }
    char *copy = (char *)malloc(len + 1);
    if (!copy) return NULL;
    memcpy(copy, path, len);
    copy[len] = '\0';
    return copy;
}

static char *default_unpack_dir(const char *lbf_path) {
    size_t len = strlen(lbf_path);
    if (has_lbf_extension(lbf_path) && len > 4) {
        char *out = (char *)malloc(len - 4 + 1);
        if (!out) return NULL;
        memcpy(out, lbf_path, len - 4);
        out[len - 4] = '\0';
        return out;
    }
    const char *suffix = "_unpacked";
    size_t slen = strlen(suffix);
    char *out = (char *)malloc(len + slen + 1);
    if (!out) return NULL;
    memcpy(out, lbf_path, len);
    memcpy(out + len, suffix, slen + 1);
    return out;
}

static char *default_pack_file(const char *dir_path) {
    char *clean = strip_trailing_slashes(dir_path);
    if (!clean) return NULL;
    size_t len = strlen(clean);
    char *out = (char *)malloc(len + 4 + 1);
    if (!out) {
        free(clean);
        return NULL;
    }
    memcpy(out, clean, len);
    memcpy(out + len, ".lbf", 5);
    free(clean);
    return out;
}

static bool path_is_directory(const char *utf8_path) {
#ifdef _WIN32
    int needed = MultiByteToWideChar(CP_UTF8, 0, utf8_path, -1, NULL, 0);
    if (needed <= 0) return false;
    wchar_t *wpath = (wchar_t *)malloc((size_t)needed * sizeof(wchar_t));
    if (!wpath) return false;
    MultiByteToWideChar(CP_UTF8, 0, utf8_path, -1, wpath, needed);
    DWORD attrs = GetFileAttributesW(wpath);
    free(wpath);
    return (attrs != INVALID_FILE_ATTRIBUTES) && ((attrs & FILE_ATTRIBUTE_DIRECTORY) != 0);
#else
    struct stat st;
    if (stat(utf8_path, &st) != 0) return false;
    return S_ISDIR(st.st_mode);
#endif
}

static int run_cli(int argc, char **argv) {
    const char *prog = (argc > 0 && argv[0]) ? argv[0] : "lbf_tool";
    lbf_options_t opts = {false, false};

    const char *pos_args[4] = {NULL, NULL, NULL, NULL};
    int pos_count = 0;

    for (int i = 1; i < argc; ++i) {
        const char *arg = argv[i];
        if (strcmp(arg, "-h") == 0 || strcmp(arg, "--help") == 0) {
            print_usage(prog);
            return 0;
        } else if (strcmp(arg, "-v") == 0 || strcmp(arg, "--verbose") == 0) {
            opts.verbose = true;
        } else if (strcmp(arg, "-q") == 0 || strcmp(arg, "--quiet") == 0) {
            opts.quiet = true;
        } else {
            if (pos_count < 4) {
                pos_args[pos_count++] = arg;
            } else {
                fprintf(stderr, "Error: too many arguments.\n\n");
                print_usage(prog);
                return 1;
            }
        }
    }

    if (pos_count == 0) {
        print_usage(prog);
        return 1;
    }

    const char *cmd = pos_args[0];

    /* Unpack command */
    if (strcmp(cmd, "unpack") == 0 || strcmp(cmd, "u") == 0 ||
        strcmp(cmd, "x") == 0 || strcmp(cmd, "-u") == 0) {
        if (pos_count < 2 || pos_count > 3) {
            fprintf(stderr, "Error: unpack requires <input.lbf> [output_dir].\n");
            return 1;
        }
        const char *in_lbf = pos_args[1];
        char *owned_out = NULL;
        const char *out_dir = (pos_count == 3) ? pos_args[2] : (owned_out = default_unpack_dir(in_lbf));
        if (!out_dir) {
            fprintf(stderr, "Error: out of memory.\n");
            return 1;
        }

        lbf_stats_t stats = {0, 0};
        lbf_status_t st = lbf_unpack(in_lbf, out_dir, &opts, &stats);
        if (st != LBF_OK) {
            fprintf(stderr, "Error unpacking '%s': %s\n", in_lbf, lbf_strerror(st));
            free(owned_out);
            return 1;
        }
        if (!opts.quiet) {
            printf("Unpacked %zu file(s) (%llu bytes) from '%s' to '%s'.\n",
                   stats.file_count, (unsigned long long)stats.total_data_bytes, in_lbf, out_dir);
        }
        free(owned_out);
        return 0;
    }

    /* Pack command */
    if (strcmp(cmd, "pack") == 0 || strcmp(cmd, "p") == 0 ||
        strcmp(cmd, "c") == 0 || strcmp(cmd, "-p") == 0) {
        if (pos_count < 2 || pos_count > 3) {
            fprintf(stderr, "Error: pack requires <input_dir> [output.lbf].\n");
            return 1;
        }
        const char *in_dir = pos_args[1];
        char *owned_out = NULL;
        const char *out_lbf = (pos_count == 3) ? pos_args[2] : (owned_out = default_pack_file(in_dir));
        if (!out_lbf) {
            fprintf(stderr, "Error: out of memory.\n");
            return 1;
        }

        lbf_stats_t stats = {0, 0};
        lbf_status_t st = lbf_pack(in_dir, out_lbf, &opts, &stats);
        if (st != LBF_OK) {
            fprintf(stderr, "Error packing '%s': %s\n", in_dir, lbf_strerror(st));
            free(owned_out);
            return 1;
        }
        if (!opts.quiet) {
            printf("Packed %zu file(s) (%llu bytes) from '%s' to '%s'.\n",
                   stats.file_count, (unsigned long long)stats.total_data_bytes, in_dir, out_lbf);
        }
        free(owned_out);
        return 0;
    }

    /* List command */
    if (strcmp(cmd, "list") == 0 || strcmp(cmd, "l") == 0 ||
        strcmp(cmd, "ls") == 0 || strcmp(cmd, "-l") == 0) {
        if (pos_count != 2) {
            fprintf(stderr, "Error: list requires <input.lbf>.\n");
            return 1;
        }
        const char *in_lbf = pos_args[1];
        lbf_status_t st = lbf_list(in_lbf, &opts, NULL);
        if (st != LBF_OK) {
            fprintf(stderr, "Error listing '%s': %s\n", in_lbf, lbf_strerror(st));
            return 1;
        }
        return 0;
    }

    /* Auto mode: single path (drag-and-drop friendly) */
    if (pos_count == 1) {
        const char *target = pos_args[0];
        if (path_is_directory(target)) {
            char *out_lbf = default_pack_file(target);
            if (!out_lbf) {
                fprintf(stderr, "Error: out of memory.\n");
                return 1;
            }
            lbf_stats_t stats = {0, 0};
            lbf_status_t st = lbf_pack(target, out_lbf, &opts, &stats);
            if (st != LBF_OK) {
                fprintf(stderr, "Error packing '%s': %s\n", target, lbf_strerror(st));
                free(out_lbf);
                return 1;
            }
            if (!opts.quiet) {
                printf("Packed %zu file(s) (%llu bytes) from '%s' to '%s'.\n",
                       stats.file_count, (unsigned long long)stats.total_data_bytes, target, out_lbf);
            }
            free(out_lbf);
            return 0;
        } else {
            char *out_dir = default_unpack_dir(target);
            if (!out_dir) {
                fprintf(stderr, "Error: out of memory.\n");
                return 1;
            }
            lbf_stats_t stats = {0, 0};
            lbf_status_t st = lbf_unpack(target, out_dir, &opts, &stats);
            if (st != LBF_OK) {
                fprintf(stderr, "Error unpacking '%s': %s\n", target, lbf_strerror(st));
                free(out_dir);
                return 1;
            }
            if (!opts.quiet) {
                printf("Unpacked %zu file(s) (%llu bytes) from '%s' to '%s'.\n",
                       stats.file_count, (unsigned long long)stats.total_data_bytes, target, out_dir);
            }
            free(out_dir);
            return 0;
        }
    }

    fprintf(stderr, "Error: unknown command '%s'.\n\n", cmd);
    print_usage(prog);
    return 1;
}

#ifdef _WIN32
static char *win_wide_to_utf8(const wchar_t *w) {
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

int main(void) {
    SetConsoleOutputCP(CP_UTF8);

    int wargc = 0;
    LPWSTR *wargv = CommandLineToArgvW(GetCommandLineW(), &wargc);
    if (!wargv) {
        fprintf(stderr, "Error: failed to parse command line.\n");
        return 1;
    }

    char **utf8_argv = (char **)calloc((size_t)wargc, sizeof(char *));
    if (!utf8_argv) {
        LocalFree(wargv);
        return 1;
    }

    for (int i = 0; i < wargc; ++i) {
        utf8_argv[i] = win_wide_to_utf8(wargv[i]);
        if (!utf8_argv[i]) {
            for (int j = 0; j < i; ++j) free(utf8_argv[j]);
            free(utf8_argv);
            LocalFree(wargv);
            return 1;
        }
    }

    int rc = run_cli(wargc, utf8_argv);

    for (int i = 0; i < wargc; ++i) free(utf8_argv[i]);
    free(utf8_argv);
    LocalFree(wargv);
    return rc;
}
#else
int main(int argc, char **argv) {
    return run_cli(argc, argv);
}
#endif
