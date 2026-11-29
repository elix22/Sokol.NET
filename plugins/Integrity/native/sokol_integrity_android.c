/* sokol_integrity_android.c -- Play Integrity (Standard API) bridge for Sokol.NET.
   The Play work lives in the Java helper com.sokol.integrity.SokolIntegrity (platform/android/java/, wired via
   AndroidJavaSource_sokolintegrityPath); this file forwards calls to it and keeps the answers it pushes back through
   nativeOnResult until the app takes them.
   Requires: sapp_android_get_native_activity() (sokol_app.h), com.google.android.play:integrity (gradle-deps.txt). */
#include "sokol_integrity_ops.h"
#include <android/native_activity.h>
#include <jni.h>
#include <stdlib.h>

extern const void* sapp_android_get_native_activity(void);

static jclass    _si_class;
static jmethodID _si_prepare_m;
static jmethodID _si_request_m;

static JNIEnv* _si_env(void)
{
    ANativeActivity* activity = (ANativeActivity*)sapp_android_get_native_activity();
    if (!activity) return NULL;
    JNIEnv* env = NULL;
    (*activity->vm)->AttachCurrentThread(activity->vm, &env, NULL);
    return env;                                   /* never detached: sokol reuses this thread */
}

/* The helper class through the activity's ClassLoader (FindClass on a native thread cannot see app classes). */
static int _si_resolve(JNIEnv* env)
{
    if (_si_class) return 1;
    ANativeActivity* activity = (ANativeActivity*)sapp_android_get_native_activity();
    if (!activity) return 0;
    jclass    ldrCls    = (*env)->FindClass(env, "java/lang/ClassLoader");
    jmethodID loadClass = (*env)->GetMethodID(env, ldrCls, "loadClass", "(Ljava/lang/String;)Ljava/lang/Class;");
    jclass    actCls    = (*env)->GetObjectClass(env, activity->clazz);
    jmethodID getLdr    = (*env)->GetMethodID(env, actCls, "getClassLoader", "()Ljava/lang/ClassLoader;");
    jobject   loader    = (*env)->CallObjectMethod(env, activity->clazz, getLdr);
    jstring   name      = (*env)->NewStringUTF(env, "com.sokol.integrity.SokolIntegrity");
    jclass    cls       = (jclass)(*env)->CallObjectMethod(env, loader, loadClass, name);
    (*env)->DeleteLocalRef(env, name);
    (*env)->DeleteLocalRef(env, loader);
    (*env)->DeleteLocalRef(env, actCls);
    (*env)->DeleteLocalRef(env, ldrCls);
    if (!cls || (*env)->ExceptionCheck(env)) { (*env)->ExceptionClear(env); return 0; }
    _si_class     = (jclass)(*env)->NewGlobalRef(env, cls);
    _si_prepare_m = (*env)->GetStaticMethodID(env, _si_class, "prepare", "(Landroid/app/Activity;IJ)V");
    _si_request_m = (*env)->GetStaticMethodID(env, _si_class, "request", "(ILjava/lang/String;)V");
    (*env)->DeleteLocalRef(env, cls);
    if ((*env)->ExceptionCheck(env) || !_si_prepare_m || !_si_request_m) { (*env)->ExceptionClear(env); _si_class = NULL; return 0; }
    return 1;
}

int sokolintegrity_supported(void) { return 1; }

int sokolintegrity_prepare(const char* cloud_project_number)
{
    int op = _si_begin();
    if (!op) return 0;
    JNIEnv* env = _si_env();
    ANativeActivity* activity = (ANativeActivity*)sapp_android_get_native_activity();
    long long number = cloud_project_number ? strtoll(cloud_project_number, NULL, 10) : 0;
    if (!env || !activity || !_si_resolve(env)) { _si_finish(op, SOKOLINTEGRITY_FAILED, -100, "no helper class"); return op; }
    (*env)->CallStaticVoidMethod(env, _si_class, _si_prepare_m, activity->clazz, (jint)op, (jlong)number);
    if ((*env)->ExceptionCheck(env)) { (*env)->ExceptionClear(env); _si_finish(op, SOKOLINTEGRITY_FAILED, -101, "prepare threw"); }
    return op;
}

int sokolintegrity_request(const char* data, const char* key_id)
{
    (void)key_id;
    int op = _si_begin();
    if (!op) return 0;
    JNIEnv* env = _si_env();
    if (!env || !_si_resolve(env)) { _si_finish(op, SOKOLINTEGRITY_FAILED, -100, "no helper class"); return op; }
    jstring jdata = (*env)->NewStringUTF(env, data ? data : "");
    (*env)->CallStaticVoidMethod(env, _si_class, _si_request_m, (jint)op, jdata);
    if ((*env)->ExceptionCheck(env)) { (*env)->ExceptionClear(env); _si_finish(op, SOKOLINTEGRITY_FAILED, -101, "request threw"); }
    (*env)->DeleteLocalRef(env, jdata);
    return op;
}

int sokolintegrity_generate_key(void) { return 0; }
int sokolintegrity_attest(const char* key_id, const char* challenge_b64) { (void)key_id; (void)challenge_b64; return 0; }

/* Upcall from com.sokol.integrity.SokolIntegrity (any thread). */
JNIEXPORT void JNICALL
Java_com_sokol_integrity_SokolIntegrity_nativeOnResult(JNIEnv* env, jclass cls, jint op, jint ok, jint err, jstring text)
{
    (void)cls;
    const char* s = text ? (*env)->GetStringUTFChars(env, text, NULL) : NULL;
    _si_finish((int)op, ok ? SOKOLINTEGRITY_DONE : SOKOLINTEGRITY_FAILED, (int)err, s);
    if (s) (*env)->ReleaseStringUTFChars(env, text, s);
}
