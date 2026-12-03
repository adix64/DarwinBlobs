# Spermville

Unity game `darwinblobs` in the Bat Gizmo Games studio workspace.

Official title: **Spermville**. Canonical project/repository slug and artifact prefix: `spermville`. Android application ID and existing player/service identities are preserved; see [the naming migration](BRANDING_MIGRATION.md).

The latest playtest corrections restore the animated Voronoi field and continuous single flagellum, retain newer bacteria/eyes, stabilize evolution and movement, and provide recovery after three meaningful evolutions. See [implementation and desktop evidence](CORRECTIONS_20261128.md); earlier living-ecosystem notes are historical.

## Mandatory Android APK distribution (permanent studio rule)

Every successful Android APK build automatically reserves increasing Android/project versions, captures source provenance, verifies package/signature/integrity and publishes `<apkName>_v<versionName>_b<versionCode>.apk` to the studio `PhoneAPKs/` folder. Only its latest verified APK stays there; superseded phone APKs are archived outside that folder before permanent cleanup. The shared distribution write is authorized even for game-only sessions. Preserve application ID, pinned signer and player data; never bypass the build hooks or copy unverified APKs manually. See [the studio convention](../docs/ANDROID_APKS.md) and this game's `AGENTS.md`. Version-specific delivery notes below/above are historical evidence; the distribution receipt identifies the current phone build.
