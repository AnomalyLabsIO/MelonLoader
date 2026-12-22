#include <stddef.h>
#include <string.h>
#include <wchar.h>
#define API __declspec(dllexport)

typedef struct { int flags, type; } Field;
typedef struct { int inherited; Field field; } Owner;
static Owner other, target;
static Owner *assemblies[] = { NULL, &other, &target };
static int trace, initialized, fallback_probes, acknowledged;
API int fallback_calls(void) { return fallback_probes; }
API int MelonLoader_OfflineAdvance(int stage)
{
    if (stage == 1 && acknowledged == 0)
        acknowledged = 1;
    else if (stage == 2 && acknowledged == 1)
        acknowledged = 2;
    else
        return 0;
    return 1;
}

enum { V14, V15, NO_REVISION, WRONG_BYTE, MUTABLE, SPLIT, AMBIGUOUS, ZERO };
static Owner version, alternate;
static Field major, minor, revision, duplicate_major;
static int version_case, version_ready;

API void configure_version(int scenario)
{
    version_case = scenario;
    version_ready = 0;
    major.flags = minor.flags = revision.flags = duplicate_major.flags = 0x36;
    major.type = minor.type = revision.type = duplicate_major.type = 0x05;
    if (scenario == WRONG_BYTE) minor.type = 8;
    if (scenario == MUTABLE) revision.flags = 0x16;
}

enum { LAZY, WARM, EMPTY, MISSING, WRONG_ELEMENT, GETTER_ERROR, STRING_ERROR, IGNORED_WRITE, DUPLICATE, WARM_APPEND, WRONG_GETTER,
       BOTH, READ_ONLY_CACHE, DIRECT, DIRECT_WARM, DIRECT_LITERAL, DIRECT_IGNORED };
typedef struct { unsigned length; wchar_t *items[3]; } Array;
static Owner startup, second, element;
static Field legacy = { 0x36, 0x1d };
static wchar_t steam[] = L"-steam", prefix[] = L"-noauth-extra", noauth[] = L"-noauth";
static Array original, replacement, *cache;
static int mode, cache_probed, args_initialized, reads, writes, allocations, handles, invalid;
static unsigned barriers;

API void configure_args(int scenario)
{
    mode = scenario;
    cache_probed = args_initialized = reads = writes = allocations = handles = invalid = 0;
    barriers = 0;
    startup.field.flags = mode == DIRECT_LITERAL ? 0x56 : mode >= DIRECT ? 0x36 : 0x11;
    if (mode == READ_ONLY_CACHE) startup.field.flags |= 0x20;
    startup.field.type = 0x1d; // SZARRAY
    second = startup;
    element.field.type = mode == WRONG_ELEMENT ? 8 : 0x0e;
    original.length = mode == EMPTY ? 0 : 2;
    original.items[0] = steam;
    original.items[1] = mode == WARM || mode == DIRECT_WARM ? noauth : prefix;
    cache = mode == WARM || mode == WARM_APPEND ? &original : NULL;
    memset(&replacement, 0, sizeof(replacement));
}

API int args_ok(void)
{
    if (invalid || handles)
        return 0;
    if (!initialized || mode == MISSING || mode == WRONG_ELEMENT || mode == DUPLICATE ||
        mode == WRONG_GETTER || mode == READ_ONLY_CACHE || mode == DIRECT_LITERAL)
        return !reads && !writes && !allocations;
    if (mode == WARM || mode == GETTER_ERROR || mode == DIRECT_WARM)
        return reads == 1 && !writes && !allocations;
    if (mode == STRING_ERROR)
        return reads == 1 && !writes && cache == &original;
    return reads == 2 && writes == 1 && allocations == 1 &&
        cache == (mode == IGNORED_WRITE || mode == DIRECT_IGNORED ? &original : &replacement);
}

API void configure(int flags, int type, int inherited, int duplicate, int ready)
{
    trace = fallback_probes = 0;
    initialized = ready;
    target.field.flags = flags;
    target.field.type = type;
    target.inherited = inherited;
    other.field.flags = duplicate ? flags : 0;
    other.field.type = type;
}

// One digit per call records lookup, class initialization, then the write.
API int calls(void) { return trace; }
API void *il2cpp_domain_get(void)
{
    trace = trace * 10 + 1;
    return initialized ? assemblies : NULL;
}
API Owner **il2cpp_domain_get_assemblies(void *domain, size_t *size)
{
    *size = sizeof(assemblies) / sizeof(*assemblies);
    return domain;
}
API Owner *il2cpp_assembly_get_image(Owner *assembly) { return assembly; }
API Owner *il2cpp_class_from_name(Owner *image, const char *ns, const char *name)
{
    if (!strcmp(name, "Version") && !strcmp(ns, "GameCore"))
    {
        if (image == (version_case == V14 ? &other : &target)) return &version;
        return version_case == SPLIT || version_case == AMBIGUOUS ? &alternate : NULL;
    }
    if (!strcmp(name, "StartupArgs") && !strcmp(ns, mode == WARM || mode == WARM_APPEND ? "System" : ""))
        return image == &target ? &startup : (mode == DUPLICATE ? &second : NULL);
    if (!*ns && !strcmp(name, "CustomNetworkManager"))
        return image == &target || other.field.flags ? image : NULL;

    if (!strcmp(name, "LauncherCommunicator") || !strcmp(name, "CentralServer") || !strcmp(name, "CentralAuthManager"))
        fallback_probes++;
    if (image != &target) return NULL;
    if (!*ns && (!strcmp(name, "NativeHttp") || !strcmp(name, "LauncherCommunicator") || !strcmp(name, "CentralServer")))
        return &target;
    if (!strcmp(ns, "CentralAuth") && !strcmp(name, "CentralAuthManager")) return &target;
    if (!strcmp(ns, "Utils.Http.SDR") && !strcmp(name, "SteamDatagramRelayHandler")) return &target;
    return NULL;
}
API Field *il2cpp_class_get_field_from_name(Owner *owner, const char *name)
{
    if (owner == &version || owner == &alternate)
    {
        if (!strcmp(name, "Major"))
            return owner == &version ? &major : version_case == AMBIGUOUS ? &duplicate_major : NULL;
        if (!strcmp(name, "Minor") && owner == &version) return &minor;
        if (!strcmp(name, "Revision") && version_case != NO_REVISION &&
            owner == (version_case == SPLIT ? &alternate : &version)) return &revision;
        return NULL;
    }
    if (owner == &startup || owner == &second)
    {
        if (!strcmp(name, "_argsCache"))
        {
            cache_probed = 1;
            return mode != MISSING && mode < DIRECT ? &owner->field : NULL;
        }
        if (strcmp(name, "Args")) return NULL;
        if (!cache_probed || (mode != MISSING && mode < DIRECT)) invalid = 1;
        if (mode == BOTH || mode == READ_ONLY_CACHE) return &legacy;
        return mode >= DIRECT ? &owner->field : NULL;
    }
    return !strcmp(name, "Modded") ? &owner->field : NULL;
}
API Owner *il2cpp_field_get_parent(Field *field)
{
    if (field == &duplicate_major || (field == &revision && version_case == SPLIT)) return &alternate;
    if (field == &major || field == &minor || field == &revision) return &version;
    if (field == &startup.field || field == &legacy) return &startup;
    if (field == &second.field) return &second;
    return field == &target.field && !target.inherited ? &target : &other;
}
API int il2cpp_field_get_flags(Field *field) { return field->flags; }
API int *il2cpp_field_get_type(Field *field) { return &field->type; }
API int il2cpp_type_get_type(int *type) { return *type; }
API Owner *il2cpp_type_get_class_or_element_class(int *type) { return *type == 0x1d ? &element : NULL; }
API int *il2cpp_class_get_type(Owner *owner) { return &owner->field.type; }
API void il2cpp_runtime_class_init(Owner *owner)
{
    if (owner == &version) { version_ready = 1; return; }
    if (owner == &startup) { args_initialized = 1; if (mode >= DIRECT) cache = &original; return; }
    trace = trace * 10 + (owner == &target ? 2 : 9);
}
API void il2cpp_field_static_get_value(Field *field, void *value)
{
    if (field == &major || field == &minor || field == &revision)
    {
        *(unsigned char *)value = (unsigned char)(!version_ready || version_case == ZERO ? 0 :
            version_case == V14 ? (field == &major ? 14 : field == &minor ? 2 : 9) : field == &major ? 15 : 0);
        return;
    }
    if (field == &target.field)
    {
        *(unsigned char *)value = trace == 123 ? 1 : 0;
        return;
    }
    if (mode < DIRECT || field != &startup.field || !args_initialized) invalid = 1;
    reads++;
    *(Array **)value = cache;
}
API void il2cpp_field_static_set_value(Field *field, void *value)
{
    if (field == &startup.field)
    {
        writes++;
        if (value != &replacement || cache != &original || replacement.length != original.length + 1 ||
            barriers != (1u << replacement.length) - 1 ||
            (mode != EMPTY && (replacement.items[0] != steam || replacement.items[1] != prefix)) ||
            replacement.items[original.length] != noauth)
            invalid = 1;
        if (mode != IGNORED_WRITE && mode != DIRECT_IGNORED) cache = &replacement;
        return;
    }
    trace = trace * 10 + (field == &target.field && *(unsigned char *)value == 1 ? 3 : 9);
}

API Owner *il2cpp_class_get_methods(Owner *owner, void **iterator)
{
    if (*iterator || mode >= DIRECT || owner != &startup) return NULL;
    *iterator = owner;
    return owner;
}
API unsigned il2cpp_method_get_param_count(Owner *method) { return method != &startup; }
API const char *il2cpp_method_get_name(Owner *method) { return method == &startup ? "get_Args" : ""; }
API unsigned char il2cpp_method_is_generic(Owner *method) { return method != &startup; }
API unsigned char il2cpp_method_is_instance(Owner *method) { return method != &startup; }
API int *il2cpp_method_get_return_type(Owner *method) { return mode == WRONG_GETTER ? &element.field.type : &method->field.type; }
API unsigned char il2cpp_type_equals(int *a, int *b) { return *a == *b; }
API Array *il2cpp_runtime_invoke(Owner *method, void *obj, void **params, void **exception)
{
    if (!args_initialized || method != &startup || obj || params) invalid = 1;
    reads++;
    *exception = mode == GETTER_ERROR ? &startup : NULL;
    if (*exception) return NULL;
    if (!cache) cache = &original;
    return cache;
}

API unsigned il2cpp_array_length(Array *array) { return array->length; }
API unsigned il2cpp_array_object_header_size(void) { return (unsigned)offsetof(Array, items); }
API int il2cpp_string_length(wchar_t *str) { return (int)wcslen(str); }
API wchar_t *il2cpp_string_chars(wchar_t *str) { return str; }
API wchar_t *il2cpp_string_new(const char *str)
{
    if (handles != 1 || strcmp(str, "-noauth")) invalid = 1;
    return mode == STRING_ERROR ? NULL : noauth;
}
API Array *il2cpp_array_new(Owner *type, size_t length)
{
    allocations++;
    if (type != &element || length != original.length + 1) { invalid = 1; return NULL; }
    replacement.length = (unsigned)length;
    return &replacement;
}
API void *il2cpp_gchandle_new(void *obj, unsigned char pinned)
{
    (void)pinned;
    if (obj != &replacement) invalid = 1;
    handles++;
    return obj;
}
API void il2cpp_gchandle_free(void *handle)
{
    if (handle != &replacement || !handles) invalid = 1;
    handles--;
}
API void il2cpp_gc_wbarrier_set_field(Array *array, wchar_t **slot, wchar_t *value)
{
    for (unsigned i = 0; i < replacement.length; i++)
    {
        if (array == &replacement && slot == &replacement.items[i])
        {
            barriers |= 1u << i;
            *slot = value;
            return;
        }
    }
    invalid = 1;
}
