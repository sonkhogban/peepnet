// Нативный помощник Peepnet: грузит BPF-программу connect.bpf.o и печатает
// события connect() по строке на соединение. Запускается программой от root.
// Запуск: peepnet-ebpf <connect.bpf.o>
// stdout: "ready" после прикрепления, затем строки
//   "connect tgid=%u tid=%u uid=%u fd=%d af=%s addr=%s port=%u comm=%s"
// stderr: диагностические строки libbpf и свои.
// Останавливается по SIGTERM/SIGINT, код выхода 0.
// Сборка: clang -O2 -g peepnet-ebpf.c -o peepnet-ebpf <libbpf.a> <libelf.a> -lz
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <errno.h>
#include <signal.h>
#include <arpa/inet.h>
#include <netinet/in.h>
#include <linux/types.h>
#include <bpf/libbpf.h>
#include <bpf/bpf.h>

struct connect_event {
    __u32 tgid;
    __u32 tid;
    __u32 uid;
    __s32 fd;
    __u16 family;
    __u16 port;
    __u32 addr_v4;
    __u8  addr_v6[16];
    char  comm[16];
};

static volatile sig_atomic_t g_stop = 0;

static void on_signal(int sig)
{
    (void)sig;
    g_stop = 1;
}

static int handle_event(void *ctx, void *data, size_t size)
{
    (void)ctx;
    if (size < sizeof(struct connect_event))
        return 0;
    const struct connect_event *ev = data;
    char addr[INET6_ADDRSTRLEN] = {0};
    char comm[17] = {0};
    const char *fam = ev->family == AF_INET ? "IPv4" : "IPv6";
    if (ev->family == AF_INET)
        inet_ntop(AF_INET, &ev->addr_v4, addr, sizeof(addr));
    else
        inet_ntop(AF_INET6, ev->addr_v6, addr, sizeof(addr));
    memcpy(comm, ev->comm, 16);
    printf("connect tgid=%u tid=%u uid=%u fd=%d af=%s addr=%s port=%u comm=%s\n",
           ev->tgid, ev->tid, ev->uid, ev->fd, fam, addr, ntohs(ev->port), comm);
    return 0;
}

int main(int argc, char **argv)
{
    if (argc != 2) {
        fprintf(stderr, "использование: %s <connect.bpf.o>\n", argv[0]);
        return 2;
    }
    const char *obj_path = argv[1];

    setvbuf(stdout, NULL, _IOLBF, 0);
    libbpf_set_strict_mode(LIBBPF_STRICT_ALL);

    struct bpf_object *obj = bpf_object__open_file(obj_path, NULL);
    if (!obj) {
        fprintf(stderr, "не удалось открыть %s: %s\n", obj_path, strerror(errno));
        return 1;
    }
    if (bpf_object__load(obj)) {
        fprintf(stderr, "не удалось загрузить BPF-программу: %s\n", strerror(errno));
        return 1;
    }
    struct bpf_program *prog = bpf_object__find_program_by_name(obj, "trace_connect");
    if (!prog) {
        fprintf(stderr, "программа trace_connect не найдена\n");
        return 1;
    }
    struct bpf_link *link = bpf_program__attach(prog);
    if (!link) {
        fprintf(stderr, "не удалось прикрепить: %s\n", strerror(errno));
        return 1;
    }

    int map_fd = bpf_object__find_map_fd_by_name(obj, "events");
    if (map_fd < 0) {
        fprintf(stderr, "карта events не найдена\n");
        return 1;
    }
    struct ring_buffer *rb = ring_buffer__new(map_fd, handle_event, NULL, NULL);
    if (!rb) {
        fprintf(stderr, "не удалось создать ring buffer\n");
        return 1;
    }

    signal(SIGINT, on_signal);
    signal(SIGTERM, on_signal);

    printf("ready\n");

    while (!g_stop) {
        int ret = ring_buffer__poll(rb, 100);
        if (ret == -EINTR)
            continue;
        if (ret < 0) {
            fprintf(stderr, "ring_buffer__poll: %d\n", ret);
            break;
        }
    }

    ring_buffer__free(rb);
    bpf_link__destroy(link);
    bpf_object__close(obj);
    return 0;
}
