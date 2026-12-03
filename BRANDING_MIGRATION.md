# Spermville naming migration

The commercial title is **Spermville**, published by **Bat Gizmo Games**. The project/repository slug and Android artifact prefix are `spermville`. The stable internal project ID remains `darwinblobs`; Android application ID `com.BatGizmoGames.DarwinsBlobs` is preserved exactly. This file records the 4 December 2026 naming migration; earlier delivery documents and artifact names are historical evidence.

## Compatibility boundaries

Only commercial labels, current documentation, and artifact naming change. Existing asset paths, GUIDs, `.meta` files, class names, namespaces, save keys, achievements, purchases, advertising and platform-service identifiers remain authoritative. No signing certificate or keystore changes are part of this migration. iOS and other established application identifiers remain unchanged.

The shared naming registry, original-state manifest, release-readiness evidence and migration validation live at the studio root. Android version reservations and verified APK publication still run through `BGPhoneApkBuild` and `BatGizmoSDK/Tools~/phone_apks.py`; historical APKs must never be renamed or republished as new builds. `spermville_v<versionName>_b<versionCode>.apk` is the new filename form.

## Player data

The Android package remains unchanged, so the existing Android data and PlayerPrefs namespaces are retained. The studio storage-compatibility layer preserves the original desktop save directory and copies only absent Windows PlayerPrefs values into the renamed company/product namespace; original values remain available. This static compatibility design does not establish a successful upgrade from a Google Play-signed historical installation. A physical-device, correctly signed upgrade test remains required.

## Intentional legacy names

`Darwin's Blobs` in historical reports, internal source identifiers, original artifact paths, service registrations and compatibility storage is intentional. Third-party assets and their credits are not rebranded. Existing game mechanics, authored art and visual materials remain unchanged.

## Verification

Source edits preserve all existing `.meta` bytes and package/service identifiers. The studio migration report records actual compilation, package, signing and device checks; this document does not claim builds or device testing by itself.
