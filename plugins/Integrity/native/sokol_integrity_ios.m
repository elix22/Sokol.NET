/* sokol_integrity_ios.m -- Apple App Attest (DeviceCheck) for Sokol.NET (iOS 14+).
   No Info.plist key. The App Attest environment: development for development-signed builds; production for App Store /
   TestFlight builds (Apple always uses production there), or set the com.apple.developer.devicecheck.appattest-environment
   entitlement. */
#import <Foundation/Foundation.h>
#import <DeviceCheck/DeviceCheck.h>
#import <CommonCrypto/CommonDigest.h>
#include "sokol_integrity_ops.h"

static NSData* _si_sha256(NSData* d)
{
    unsigned char h[CC_SHA256_DIGEST_LENGTH];
    CC_SHA256(d.bytes, (CC_LONG)d.length, h);
    return [NSData dataWithBytes:h length:sizeof h];
}

static void _si_fail(int op, NSError* e)
{
    _si_finish(op, SOKOLINTEGRITY_FAILED, e ? (int)e.code : -100, e ? e.localizedDescription.UTF8String : "failed");
}

int sokolintegrity_supported(void)
{
    if (@available(iOS 14.0, *)) return DCAppAttestService.sharedService.supported ? 1 : 0;
    return 0;
}

int sokolintegrity_prepare(const char* cloud_project_number)
{
    (void)cloud_project_number;
    int op = _si_begin();
    if (op) _si_finish(op, SOKOLINTEGRITY_DONE, 0, "");
    return op;
}

int sokolintegrity_generate_key(void)
{
    int op = _si_begin();
    if (!op) return 0;
    if (@available(iOS 14.0, *))
    {
        [DCAppAttestService.sharedService generateKeyWithCompletionHandler:^(NSString* keyId, NSError* error) {
            if (keyId) _si_finish(op, SOKOLINTEGRITY_DONE, 0, keyId.UTF8String); else _si_fail(op, error);
        }];
    }
    else _si_finish(op, SOKOLINTEGRITY_FAILED, -1, "iOS 14 needed");
    return op;
}

int sokolintegrity_attest(const char* key_id, const char* challenge_b64)
{
    int op = _si_begin();
    if (!op) return 0;
    NSString* key = [NSString stringWithUTF8String:key_id ? key_id : ""];
    NSData* challenge = [[NSData alloc] initWithBase64EncodedString:[NSString stringWithUTF8String:challenge_b64 ? challenge_b64 : ""] options:0];
    if (!challenge || key.length == 0) { _si_finish(op, SOKOLINTEGRITY_FAILED, -2, "bad key id / challenge"); return op; }
    if (@available(iOS 14.0, *))
    {
        [DCAppAttestService.sharedService attestKey:key clientDataHash:_si_sha256(challenge) completionHandler:^(NSData* att, NSError* error) {
            if (att) _si_finish(op, SOKOLINTEGRITY_DONE, 0, [att base64EncodedStringWithOptions:0].UTF8String); else _si_fail(op, error);
        }];
    }
    else _si_finish(op, SOKOLINTEGRITY_FAILED, -1, "iOS 14 needed");
    return op;
}

int sokolintegrity_request(const char* data, const char* key_id)
{
    int op = _si_begin();
    if (!op) return 0;
    NSString* key = [NSString stringWithUTF8String:key_id ? key_id : ""];
    NSData* clientData = [NSData dataWithBytes:data ? data : "" length:data ? strlen(data) : 0];
    if (key.length == 0) { _si_finish(op, SOKOLINTEGRITY_FAILED, -2, "no key id"); return op; }
    if (@available(iOS 14.0, *))
    {
        [DCAppAttestService.sharedService generateAssertion:key clientDataHash:_si_sha256(clientData) completionHandler:^(NSData* a, NSError* error) {
            if (a) _si_finish(op, SOKOLINTEGRITY_DONE, 0, [a base64EncodedStringWithOptions:0].UTF8String); else _si_fail(op, error);
        }];
    }
    else _si_finish(op, SOKOLINTEGRITY_FAILED, -1, "iOS 14 needed");
    return op;
}
