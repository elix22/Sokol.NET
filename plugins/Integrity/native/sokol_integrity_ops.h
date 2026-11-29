/* sokol_integrity_ops.h -- the operation table both backends share (included once per backend .c / .m). */
#include "sokol_integrity.h"
#include <pthread.h>
#include <stdlib.h>
#include <string.h>

#define _SI_SLOTS 32
typedef struct { int op, state, err; char* text; } _si_slot;
static _si_slot        _si_slots[_SI_SLOTS];
static int             _si_next;
static pthread_mutex_t _si_lock = PTHREAD_MUTEX_INITIALIZER;

/* A new pending operation's id (0 = the table is full: the oldest finished ones are dropped first). */
static int _si_begin(void)
{
    pthread_mutex_lock(&_si_lock);
    int found = -1;
    for (int i = 0; i < _SI_SLOTS && found < 0; i++) if (_si_slots[i].op == 0) found = i;
    if (found < 0)
        for (int i = 0; i < _SI_SLOTS && found < 0; i++)
            if (_si_slots[i].state != SOKOLINTEGRITY_PENDING) { free(_si_slots[i].text); found = i; }
    if (found < 0)                                  /* all pending (answers that never came): the oldest goes */
    {
        found = 0;
        for (int i = 1; i < _SI_SLOTS; i++) if (_si_slots[i].op < _si_slots[found].op) found = i;
        free(_si_slots[found].text);
    }
    int op = 0;
    if (found >= 0)
    {
        op = ++_si_next;
        if (op <= 0) op = _si_next = 1;
        _si_slots[found] = (_si_slot){ op, SOKOLINTEGRITY_PENDING, 0, NULL };
    }
    pthread_mutex_unlock(&_si_lock);
    return op;
}

static void _si_finish(int op, int state, int err, const char* text)
{
    pthread_mutex_lock(&_si_lock);
    for (int i = 0; i < _SI_SLOTS; i++)
        if (_si_slots[i].op == op)
        {
            _si_slots[i].state = state;
            _si_slots[i].err   = err;
            _si_slots[i].text  = strdup(text ? text : "");
            break;
        }
    pthread_mutex_unlock(&_si_lock);
}

int sokolintegrity_take(int op, char* buf, int cap, int* len, int* err)
{
    int state = SOKOLINTEGRITY_UNKNOWN;
    pthread_mutex_lock(&_si_lock);
    for (int i = 0; i < _SI_SLOTS; i++)
    {
        if (_si_slots[i].op != op || op == 0) continue;
        _si_slot* s = &_si_slots[i];
        state = s->state;
        if (state == SOKOLINTEGRITY_PENDING) break;
        int n = (int)strlen(s->text);
        if (len) *len = n;
        if (err) *err = s->err;
        if (!buf || cap <= n) { if (state == SOKOLINTEGRITY_FAILED && buf && cap > 0) { memcpy(buf, s->text, (size_t)(cap - 1)); buf[cap - 1] = 0; } else break; }
        else memcpy(buf, s->text, (size_t)n + 1);
        free(s->text);
        *s = (_si_slot){ 0 };
        break;
    }
    pthread_mutex_unlock(&_si_lock);
    return state;
}
