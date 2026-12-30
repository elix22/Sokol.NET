/* sokol_gamepad_android.c -- hands calls to the Java helper com.sokol.gamepad.SokolGamepad
   (platform/android/java/, wired via AndroidJavaSource_sokolgamepadPath), which reads the controllers.
   Requires sapp_android_get_native_activity() exported from sokol_app.h. */
#include "sokol_gamepad.h"
#include <android/native_activity.h>
#include <jni.h>
#include <stdio.h>
#include <string.h>

/* Already declared in sokol_app.h; returns ANativeActivity* as const void*. */
extern const void* sapp_android_get_native_activity(void);

#define NUMBERS 11
static jclass cls; static jmethodID m_init, m_shutdown, m_read, m_name, m_rumble; static jfloatArray numbers;
static sokolgamepad_state states[SOKOLGAMEPAD_MAX];
static char names[SOKOLGAMEPAD_MAX][96];

static JNIEnv* get_env(ANativeActivity* activity)
{
    JNIEnv* env = NULL;
    if (activity) (*activity->vm)->AttachCurrentThread(activity->vm, &env, NULL); /* Stays attached: the thread is sokol's own */
    return env;
}

static bool failed(JNIEnv* env) { if (!(*env)->ExceptionCheck(env)) return false; (*env)->ExceptionDescribe(env); (*env)->ExceptionClear(env); return true; }

/* Through the activity's class loader: FindClass on a native thread doesn't see the app's classes */
static bool resolve(JNIEnv* env, ANativeActivity* activity)
{
    if (cls) return true;
    if ((*env)->PushLocalFrame(env, 16)) return false;
    jclass act = (*env)->GetObjectClass(env, activity->clazz), ldr = (*env)->FindClass(env, "java/lang/ClassLoader");
    jobject loader = (*env)->CallObjectMethod(env, activity->clazz, (*env)->GetMethodID(env, act, "getClassLoader", "()Ljava/lang/ClassLoader;"));
    jclass c = (jclass)(*env)->CallObjectMethod(env, loader, (*env)->GetMethodID(env, ldr, "loadClass", "(Ljava/lang/String;)Ljava/lang/Class;"),
        (*env)->NewStringUTF(env, "com.sokol.gamepad.SokolGamepad"));
    if (!failed(env) && c) {
        m_init = (*env)->GetStaticMethodID(env, c, "init", "(Landroid/app/Activity;)V");
        m_shutdown = (*env)->GetStaticMethodID(env, c, "shutdown", "()V");
        m_read = (*env)->GetStaticMethodID(env, c, "read", "([F)V");
        m_name = (*env)->GetStaticMethodID(env, c, "name", "(I)Ljava/lang/String;");
        m_rumble = (*env)->GetStaticMethodID(env, c, "rumble", "(IFFI)Z");
        if (!failed(env)) {
            numbers = (jfloatArray)(*env)->NewGlobalRef(env, (*env)->NewFloatArray(env, NUMBERS * SOKOLGAMEPAD_MAX));
            cls = (jclass)(*env)->NewGlobalRef(env, c);
        }
    }
    (*env)->PopLocalFrame(env, NULL);
    return cls != NULL;
}

void sokolgamepad_init(void)
{
    ANativeActivity* activity = (ANativeActivity*)sapp_android_get_native_activity(); JNIEnv* env = get_env(activity);
    if (!env || !resolve(env, activity)) return;
    (*env)->CallStaticVoidMethod(env, cls, m_init, activity->clazz); failed(env);
}

void sokolgamepad_shutdown(void)
{
    JNIEnv* env = get_env((ANativeActivity*)sapp_android_get_native_activity());
    memset(states, 0, sizeof states); memset(names, 0, sizeof names);
    if (env && cls) { (*env)->CallStaticVoidMethod(env, cls, m_shutdown); failed(env); }
}

void sokolgamepad_update(void)
{
    jfloat all[SOKOLGAMEPAD_MAX][NUMBERS]; JNIEnv* env = get_env((ANativeActivity*)sapp_android_get_native_activity());
    if (!env || !cls) return;
    (*env)->CallStaticVoidMethod(env, cls, m_read, numbers);
    if (failed(env)) return;
    (*env)->GetFloatArrayRegion(env, numbers, 0, NUMBERS * SOKOLGAMEPAD_MAX, &all[0][0]);
    for (int i = 0; i < SOKOLGAMEPAD_MAX; i++) {
        const jfloat* n = all[i]; sokolgamepad_state* s = &states[i]; bool is_new = n[0] != 0 && !s->connected;
        s->connected = (int32_t)n[0]; s->kind = (int32_t)n[1]; s->buttons = (uint32_t)n[2]; s->can_rumble = (int32_t)n[3];
        s->left_x = n[4]; s->left_y = n[5]; s->right_x = n[6]; s->right_y = n[7]; s->left_trigger = n[8]; s->right_trigger = n[9]; s->battery = n[10];
        if (!s->connected) names[i][0] = 0;
        if (is_new) {
            jstring name = (jstring)(*env)->CallStaticObjectMethod(env, cls, m_name, i);
            if (!failed(env) && name) {
                const char* text = (*env)->GetStringUTFChars(env, name, NULL);
                if (text) { snprintf(names[i], sizeof names[i], "%s", text); (*env)->ReleaseStringUTFChars(env, name, text); }
                (*env)->DeleteLocalRef(env, name);
            }
        }
    }
}

bool sokolgamepad_get(int slot, sokolgamepad_state* state)
{
    if (slot < 0 || slot >= SOKOLGAMEPAD_MAX) { memset(state, 0, sizeof *state); return false; }
    *state = states[slot]; return state->connected != 0;
}

const char* sokolgamepad_name(int slot) { return slot < 0 || slot >= SOKOLGAMEPAD_MAX ? "" : names[slot]; }

bool sokolgamepad_rumble(int slot, float low, float high, int milliseconds)
{
    JNIEnv* env = get_env((ANativeActivity*)sapp_android_get_native_activity());
    if (slot < 0 || slot >= SOKOLGAMEPAD_MAX || !states[slot].can_rumble || !env || !cls) return false;
    jboolean good = (*env)->CallStaticBooleanMethod(env, cls, m_rumble, slot, (jfloat)low, (jfloat)high, (jint)milliseconds);
    return !failed(env) && good;
}
