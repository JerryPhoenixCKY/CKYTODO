// The Apple SDK ships libarchive's link stub without its development headers.
// Declare only the public read functions used by the local timetable importer.
#include <stddef.h>
#include <stdint.h>
#include <sys/types.h>
#include <xlocale.h>
#include <CommonCrypto/CommonKeyDerivation.h>
#include <string.h>

static inline int cky_password(const uint8_t *password, size_t length, const uint8_t *salt, uint8_t *result) {
    return CCKeyDerivationPBKDF(kCCPBKDF2, (const char *)password, length, salt, 16,
                               kCCPRFHmacAlgSHA256, 600000, result, 32);
}

static inline int cky_password_matches(const uint8_t *a, const uint8_t *b) {
    return timingsafe_bcmp(a, b, 32) == 0;
}

static inline locale_t cky_archive_locale(void) {
    return newlocale(LC_CTYPE_MASK, "en_US.UTF-8", NULL);
}

struct archive;
struct archive_entry;
struct archive *archive_read_new(void);
int archive_read_support_format_zip_seekable(struct archive *);
int archive_read_open_memory(struct archive *, const void *, size_t);
int archive_read_next_header(struct archive *, struct archive_entry **);
ssize_t archive_read_data(struct archive *, void *, size_t);
int archive_read_data_skip(struct archive *);
int archive_read_free(struct archive *);
const char *archive_entry_pathname_utf8(struct archive_entry *);
const char *archive_entry_pathname(struct archive_entry *);
mode_t archive_entry_filetype(struct archive_entry *);
int64_t archive_entry_size(struct archive_entry *);
int archive_entry_is_encrypted(struct archive_entry *);

enum { CKArchiveOK = 0, CKArchiveEOF = 1 };
