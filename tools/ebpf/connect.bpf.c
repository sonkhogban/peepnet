// Прототип фазы 1: событие connect() в момент системного вызова.
// Трейспоинт syscalls/sys_enter_connect, события уходят в ring buffer.
// Компиляция: clang -O2 -g -target bpf -D__TARGET_ARCH_x86 -c connect.bpf.c
#include <linux/bpf.h>
#include <bpf/bpf_helpers.h>

char LICENSE[] SEC("license") = "GPL";

#define AF_INET_ 2
#define AF_INET6_ 10

// Плоская раскладка sockaddr: семейство (u16), порт (u16, сетевой порядок),
// адрес IPv4 (u32, смещение 4 — у IPv6 там flowinfo), адрес IPv6 (смещение 8).
struct sockaddr_flat {
    __u16 family;
    __u16 port;
    __u32 addr_v4;
    __u8  addr_v6[16];
};

struct connect_event {
    __u32 tgid;
    __u32 tid;
    __u32 uid;
    __s32 fd;
    __u16 family;
    __u16 port;      // сетевой порядок байтов
    __u32 addr_v4;   // сетевой порядок байтов
    __u8  addr_v6[16];
    char  comm[16];  // имя процесса
};

struct {
    __uint(type, BPF_MAP_TYPE_RINGBUF);
    __uint(max_entries, 1 << 12);
} events SEC(".maps");

// Контекст трейспоинта syscalls/sys_enter_connect (формат trace_event_raw_sys_enter).
struct sys_enter_connect_ctx {
    __u16 type;
    __u8  flags;
    __u8  preempt_count;
    __s32 common_pid;
    __s64 syscall_nr;
    __s64 fd;
    __u64 uservalue;
    __u64 addrlen;
};

SEC("tracepoint/syscalls/sys_enter_connect")
int trace_connect(struct sys_enter_connect_ctx *ctx)
{
    struct sockaddr_flat sa = {};

    if (ctx->uservalue == 0)
        return 0;
    if (bpf_probe_read_user(&sa, sizeof(sa), (const void *)(__u64)ctx->uservalue) != 0)
        return 0;
    if (sa.family != AF_INET_ && sa.family != AF_INET6_)
        return 0;

    struct connect_event *ev = bpf_ringbuf_reserve(&events, sizeof(struct connect_event), 0);
    if (!ev)
        return 0;

    __u64 pid_tgid = bpf_get_current_pid_tgid();
    __u64 uid_gid = bpf_get_current_uid_gid();

    ev->tgid = pid_tgid >> 32;
    ev->tid  = (__u32)pid_tgid;
    ev->uid  = (__u32)uid_gid;
    ev->fd   = (__s32)ctx->fd;
    ev->family = sa.family;
    ev->port = sa.port;
    if (sa.family == AF_INET_)
        ev->addr_v4 = sa.addr_v4;
    else
        __builtin_memcpy(ev->addr_v6, sa.addr_v6, 16);
    bpf_get_current_comm(ev->comm, sizeof(ev->comm));

    bpf_ringbuf_submit(ev, 0);
    return 0;
}
