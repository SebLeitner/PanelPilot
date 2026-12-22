// Small x64 test double for the five native entry points PanelPilot reads.
// CI builds it in a temporary SDK directory, entirely outside the product.
#include <stdint.h>
#include <string.h>
#define API __declspec(dllexport) int __stdcall

typedef struct {
    uint32_t size, version, id, request, object, definition, flags, entry, total, count;
    double utc, local;
} ClockPacket;

static ClockPacket packet;
static int session, active, fields, requested, sent;

API SimConnect_Open(void **handle, const char *name, void *wnd, unsigned msg, void *event, unsigned config) {
    if (active || strcmp(name, "PanelPilot") || wnd || msg || event || config) return -1;
    *handle = &packet;
    active = 1;
    ++session;
    fields = requested = sent = 0;
    return 0;
}

API SimConnect_Close(void *handle) {
    if (handle != &packet) return -1;
    active = 0;
    return 0;
}

API SimConnect_AddToDataDefinition(void *handle, unsigned def, const char *name, const char *units,
                                   unsigned type, float epsilon, unsigned datum) {
    if (handle != &packet || def != 1 || fields >= 2 || type != 4 || epsilon != 0 ||
        datum != UINT32_MAX || strcmp(units, "seconds") ||
        strcmp(name, fields == 0 ? "ZULU TIME" : "LOCAL TIME")) return -1;
    ++fields;
    return 0;
}

API SimConnect_RequestDataOnSimObject(void *handle, unsigned request, unsigned def, unsigned obj,
                                      unsigned period, unsigned flags, unsigned origin, unsigned interval, unsigned limit) {
    if (handle != &packet || fields != 2 || request != 1 || def != 1 || obj != 0 ||
        period != 4 || flags || origin || interval || limit) return -1;
    requested = 1;
    return 0;
}

API SimConnect_GetNextDispatch(void *handle, void **result, unsigned *size) {
    if (handle != &packet || !requested) return -1;
    if (sent) {
        if (session >= 3) sent = 0;
        return -1;
    }
    sent = 1;
    memset(&packet, 0, sizeof packet);
    packet.size = sizeof packet;
    packet.id = session == 2 ? 3 : 8; // Second connection gets a QUIT packet.
    packet.request = packet.definition = 1;
    packet.count = 2;
    packet.utc = session == 1 ? 86399.8 : 3723.8;
    packet.local = session == 1 ? 28799.8 : 32523.8;
    *result = &packet;
    *size = sizeof packet;
    return 0;
}
