"""Inspect the final Darwin APK and its staged copy; never build or modify an APK.

Package checks and guarded Unity/LZ4 readers are imported read-only from the shared
SDK. Shader evidence resolves source-GUID assets and real Material -> Shader PPtrs,
then validates/decompresses the actual GLES GPU programs. This is static package
inspection, not Android gameplay, image-quality or device-performance verification.
"""
import argparse
import hashlib
import json
import re
import struct
import sys
from datetime import datetime, timezone
from pathlib import Path
from zipfile import ZipFile

# Importing shared verification code must not create cache files in the SDK lane.
sys.dont_write_bytecode = True
DEFAULT_ROOT = Path(__file__).resolve().parents[2]
PACKAGE = "com.BatGizmoGames.DarwinsBlobs"
VERSION = {"package": PACKAGE, "name": "1.1.0", "code": 4}
PREFIX = "assets/bin/Data/"
METADATA = PREFIX + "Managed/Metadata/global-metadata.dat"
SPECS = {
    "DarwinMicrocosm": {"marker": "Darwin/LivingMicroscope", "uniforms": ["_CellAtlas", "_FlowNoise", "_Current", "_CurrentAdvection", "_WorldFrame"], "instanced": False},
    "DarwinFace": {"marker": "Darwin/LivingFace", "uniforms": ["_Gaze", "_Blink", "_Phase"], "instanced": True},
    "DarwinFlagella": {"marker": "Darwin/HistoryFlagella", "uniforms": ["_Tail1", "_Tail2", "_Tail3", "_Style"], "instanced": True},
    "DarwinNutrients": {"marker": "Darwin/NutrientOrganelles", "uniforms": ["_Color"], "instanced": True},
    "DarwinJelly": {"marker": "Darwin/JellyMembrane", "uniforms": ["_Color", "_Gulp", "_Speed"], "instanced": True},
}


def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def guid_of(source):
    match = re.search(r"^guid:\s*([0-9a-f]{32})\s*$", source.with_suffix(source.suffix + ".meta").read_text(encoding="utf-8-sig"), re.M)
    if not match:
        raise ValueError("Source GUID missing: " + str(source))
    return match.group(1)


def aligned_string(data, pos, end=None):
    end = len(data) if end is None else end
    if pos + 4 > end:
        raise ValueError("Truncated serialized string length")
    length = struct.unpack_from("<I", data, pos)[0]
    if length > 1024 * 1024 or pos + 4 + length > end:
        raise ValueError("Invalid serialized string bounds")
    return data[pos + 4:pos + 4 + length].decode("utf-8"), (pos + 4 + length + 3) // 4 * 4


def compiled_shader(shader, marker, uniforms, instanced, readers):
    """Validate Unity's platform/cache/subprogram bounds and decode real shader code."""
    record = struct.pack("<I", len(marker.encode())) + marker.encode()
    found = shader.find(record)
    if found < 0 or shader.find(record, found + 1) >= 0:
        raise ValueError("Serialized shader full name missing or ambiguous")
    pos = (found + len(record) + 3) // 4 * 4
    for unused in range(2):
        unused, pos = aligned_string(shader, pos)
    for unused in range(2):
        count = struct.unpack_from("<I", shader, pos)[0]
        pos += 4
        if count:
            raise ValueError("Unsupported custom shader dependency/editor table")
    pos = (pos + 1 + 3) // 4 * 4

    def array():
        nonlocal pos
        count = struct.unpack_from("<I", shader, pos)[0]
        pos += 4
        if count > 1024 or pos + count * 4 > len(shader):
            raise ValueError("Invalid shader cache array")
        values = list(struct.unpack_from("<" + str(count) + "I", shader, pos))
        pos += count * 4
        return values

    platforms = array()
    if not platforms:
        raise ValueError("No compiled shader platforms")
    tables = []
    for unused in range(3):
        count = struct.unpack_from("<I", shader, pos)[0]
        pos += 4
        if count != len(platforms):
            raise ValueError("Shader platform/cache table mismatch")
        tables.append([array() for unused in range(count)])
    length = struct.unpack_from("<I", shader, pos)[0]
    pos += 4
    blob = shader[pos:pos + length]
    if len(blob) != length:
        raise ValueError("Truncated shader cache blob")
    caches = []
    programs = 0
    for platform, offsets, lengths, expanded in zip(platforms, *tables):
        if not offsets or not len(offsets) == len(lengths) == len(expanded):
            raise ValueError("Empty/invalid shader platform segments")
        for offset, packed, unpacked in zip(offsets, lengths, expanded):
            if not packed or offset + packed > len(blob):
                raise ValueError("Shader cache segment exceeds blob")
            cache = readers.lz4_block(blob[offset:offset + packed], unpacked)
            count = struct.unpack_from("<I", cache)[0]
            if not 0 < count <= 65536 or 4 + 12 * count > len(cache):
                raise ValueError("Invalid GPU subprogram table")
            for i in range(count):
                begin, size, segment = struct.unpack_from("<III", cache, 4 + 12 * i)
                if not size or segment != 0 or begin + size > len(cache):
                    raise ValueError("GPU subprogram missing/truncated")
            programs += count
            caches.append(cache)
    compiled = b"".join(caches)
    symbols = {name: name.encode() in compiled for name in uniforms}
    gles = b"#version 300 es" in compiled or b"#version 310 es" in compiled
    # gl_InstanceID is compiled GLES vertex code, rather than a source pragma/name.
    gpu_instancing = b"gl_InstanceID" in compiled
    return {"compiled_platform_ids": platforms, "gpu_subprograms": programs,
            "decompressed_program_bytes": len(compiled), "decompressed_program_sha256": hashlib.sha256(compiled).hexdigest(),
            "gles3_programs_present": gles, "compiled_uniforms": symbols,
            "compiled_gpu_instancing_present": gpu_instancing, "instancing_required": instanced,
            "passed": gles and programs > 0 and all(symbols.values()) and (gpu_instancing or not instanced)}


def shader_evidence(project, archive, name, spec, readers):
    source = project / "Assets/Resources" / (name + ".shader")
    shader_guid = guid_of(source)
    result = {"shader_source": str(source.relative_to(project)), "source_sha256": digest(source),
              "source_guid": shader_guid, "expected_shader_name": spec["marker"]}
    if not re.search(r'\bShader\s+"' + re.escape(spec["marker"]) + '"', source.read_text(encoding="utf-8-sig")):
        raise ValueError("Unexpected source shader full name")

    if spec["instanced"]:
        material = source.with_suffix(".mat")
        text = material.read_text(encoding="utf-8-sig")
        if not re.search(r"m_Shader:\s*\{fileID:\s*\d+,\s*guid:\s*" + shader_guid, text):
            raise ValueError("Pinned source Material references a different Shader")
        if not re.search(r"m_EnableInstancingVariants:\s*1\s*$", text, re.M):
            raise ValueError("Pinned source Material does not retain instanced variants")
        material_guid = guid_of(material)
        entry = PREFIX + material_guid
        data, split_count = readers.serialized_bytes(archive, entry)
        objects, externals = readers.serialized_asset(data)
        candidates = []
        for path_id, (class_id, start, size) in objects.items():
            if class_id != 21:
                continue
            material_name, pointer = aligned_string(data, start, start + size)
            if material_name == name:
                candidates.append((path_id, pointer, start + size))
        if len(candidates) != 1:
            raise ValueError("Expected one pinned Material object")
        material_id, pointer, material_end = candidates[0]
        file_id, shader_id = struct.unpack_from("<iq", data, pointer)
        if file_id < 0 or file_id > len(externals):
            raise ValueError("Material shader PPtr external index invalid")
        # Player-serialized Material layout: Shader PPtr, two keyword string arrays,
        # lightmap flags, instancing bool, double-sided bool. Editor-only parent data
        # is stripped. Reject unsupported layouts instead of guessing the flag.
        flag_pos = pointer + 12
        for unused in range(2):
            count = struct.unpack_from("<I", data, flag_pos)[0]
            flag_pos += 4
            if count > 128:
                raise ValueError("Unexpected Material keyword count")
            for unused in range(count):
                unused, flag_pos = aligned_string(data, flag_pos, material_end)
        if flag_pos + 6 > material_end:
            raise ValueError("Truncated Material instancing flags")
        instancing = data[flag_pos + 4] == 1
        if not instancing:
            raise ValueError("Packaged Material's instancing flag is disabled")
        base = entry if file_id == 0 else PREFIX + externals[file_id - 1].replace("\\", "/").rsplit("/", 1)[-1]
        result["material"] = {"source": str(material.relative_to(project)), "source_sha256": digest(material),
                              "source_guid": material_guid, "serialized_entry": entry, "split_count": split_count,
                              "object_id": material_id, "shader_file_index": file_id,
                              "packaged_instancing_flag": instancing}
        shader_data, split_count = readers.serialized_bytes(archive, base)
        shader_objects, unused = readers.serialized_asset(shader_data)
        class_id, start, size = shader_objects[shader_id]
        if class_id != 48:
            raise ValueError("Material PPtr does not resolve to class-48 Shader")
    else:
        # The microscope Resource shader is loaded by its own source GUID.
        base = PREFIX + shader_guid
        shader_data, split_count = readers.serialized_bytes(archive, base)
        shader_objects, unused = readers.serialized_asset(shader_data)
        candidates = [(path_id, *obj) for path_id, obj in shader_objects.items() if obj[0] == 48]
        if len(candidates) != 1:
            raise ValueError("Expected one class-48 source-GUID microscope Shader")
        shader_id, class_id, start, size = candidates[0]
    shader = shader_data[start:start + size]
    result.update(serialized_shader_file=base, split_count=split_count, shader_object_id=shader_id,
                  shader_class_id=class_id, shader_object_bytes=size, shader_object_sha256=hashlib.sha256(shader).hexdigest())
    result["compiled"] = compiled_shader(shader, spec["marker"], spec["uniforms"], spec["instanced"], readers)
    result["passed"] = result["compiled"]["passed"]
    return result


def certificate_evidence(path, build_tools, java, verifier):
    """Read actual signing-certificate SHA-256 digests, rather than comparing DNs."""
    rc, output = verifier.run([java, "-jar", build_tools / "lib/apksigner.jar", "verify", "--print-certs", path])
    digests = sorted(set(value.lower() for value in re.findall(
        r"^Signer #\d+ certificate SHA-256 digest:\s*([0-9a-fA-F]{64})\s*$", output, re.M)))
    return {"signature_valid": rc == 0, "certificate_sha256": digests,
            "passed": rc == 0 and bool(digests)}


def upgrade_evidence(previous, current, actual_version, build_tools, java, verifier):
    """Prove the static package/signing prerequisites for an in-place update."""
    result = {"previous_apk": str(previous), "available": previous.is_file(),
              "scope": "static signing/package/version update prerequisites; does not execute an Android update or validate save migration"}
    if not result["available"]:
        result["status"] = "not_available"
        result["reason"] = "Optional previous APK is absent; upgrade signing compatibility was not tested."
        return result
    previous_hash = digest(previous)
    result["previous_sha256"] = previous_hash
    rc, badging = verifier.run([build_tools / "aapt2.exe", "dump", "badging", previous])
    match = re.search(r"package: name='([^']+)' versionCode='(\d+)' versionName='([^']*)'", badging)
    old_version = {"package": match.group(1), "code": int(match.group(2)), "name": match.group(3)} if match else None
    result["previous_version"] = old_version
    result["previous_signing"] = certificate_evidence(previous, build_tools, java, verifier)
    result["current_signing"] = certificate_evidence(current, build_tools, java, verifier)
    checks = {
        "previous_and_current_signatures_valid": result["previous_signing"]["passed"] and result["current_signing"]["passed"],
        "same_signing_certificate_sha256": bool(result["previous_signing"]["certificate_sha256"]) and
            result["previous_signing"]["certificate_sha256"] == result["current_signing"]["certificate_sha256"],
        "same_package_id": rc == 0 and old_version is not None and actual_version is not None and old_version["package"] == actual_version["package"] == PACKAGE,
        "version_code_increases": old_version is not None and actual_version is not None and actual_version["code"] > old_version["code"],
        "previous_unchanged_during_inspection": digest(previous) == previous_hash,
    }
    result["checks"] = checks
    result["passed"] = all(checks.values())
    result["status"] = "compatible_static_prerequisites" if result["passed"] else "failed_static_prerequisites"
    return result


def inspect(root, apk, phone, unity, previous):
    sys.path.insert(0, str(root / "BatGizmoSDK/Tools~"))
    import verify_artifacts
    import verify_visual_apks

    checks = {}
    result = {"schema": 1, "verified_at_utc": datetime.now(timezone.utc).isoformat(timespec="seconds"),
              "verification_level": "static Darwin APK/package/compiled-shader inspection; no Android gameplay or device performance claim",
              "apk": str(apk), "phone_apk": str(phone), "expected_version": VERSION, "checks": checks}
    try:
        project = root / "DarwinBlobs"
        config = json.loads((project / "Assets/Resources/bgconfig.json").read_text(encoding="utf-8-sig"))
        checks["source_version_is_1_1_0_code_4"] = {"package": config["packageName"], "name": config["versionName"], "code": config["versionCode"]} == VERSION
        android = unity / "Editor/Data/PlaybackEngines/AndroidPlayer"
        build_tools = android / "SDK/build-tools/36.0.0"
        java = android / "OpenJDK/bin/java.exe"
        package = verify_artifacts.verify(apk, "darwinblobs", build_tools, java)
        result["package"] = package
        checks["package_signature_abis_sdk_16kb"] = package["passed"]
        rc, badging = verify_artifacts.run([build_tools / "aapt2.exe", "dump", "badging", apk])
        match = re.search(r"package: name='([^']+)' versionCode='(\d+)' versionName='([^']*)'", badging)
        actual = {"package": match.group(1), "code": int(match.group(2)), "name": match.group(3)} if match else None
        result["actual_version"] = actual
        checks["packaged_version_is_1_1_0_code_4"] = rc == 0 and actual == VERSION
        result["upgrade_compatibility"] = upgrade_evidence(previous, apk, actual, build_tools, java, verify_artifacts)
        if result["upgrade_compatibility"]["available"]:
            checks["upgrade_signing_package_version_prerequisites"] = result["upgrade_compatibility"]["passed"]
        phone_hash = digest(phone)
        result["phone_sha256"] = phone_hash
        checks["staged_phone_hash_matches_canonical"] = phone_hash == package["sha256"]
        with ZipFile(apk) as archive:
            metadata = archive.read(METADATA)
            names = ["DarwinMicrocosm", "DarwinBlobVisual", "DarwinGame", "SetCurrent", "TickHabitat", "RecenterGeneration", "SetEcologyStyle", "LookAt", "ResetMotion"]
            tokens = {name: b"\0" + name.encode() + b"\0" in metadata for name in names}
            result["metadata_exact_tokens"] = tokens
            checks["new_runtime_metadata_packaged"] = all(tokens.values())
            shaders = {}
            for name, spec in SPECS.items():
                try:
                    shaders[name] = shader_evidence(project, archive, name, spec, verify_visual_apks)
                except Exception as error:
                    shaders[name] = {"passed": False, "error": f"{type(error).__name__}: {error}"}
                checks["compiled_shader_" + name] = shaders[name]["passed"]
            result["shaders"] = shaders
        checks["canonical_unchanged_during_inspection"] = digest(apk) == package["sha256"]
        checks["phone_unchanged_during_inspection"] = digest(phone) == phone_hash
    except Exception as error:
        result["error"] = f"{type(error).__name__}: {error}"
        checks["inspection_completed"] = False
    result["passed"] = bool(checks) and all(checks.values())
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--root", type=Path, default=DEFAULT_ROOT)
    parser.add_argument("--apk", type=Path)
    parser.add_argument("--phone", type=Path)
    parser.add_argument("--previous", type=Path, help="Previous APK for optional signing/package/version upgrade compatibility (default Darwin 1.0.2)")
    parser.add_argument("--unity", type=Path, default=Path("C:/Program Files/Unity/Hub/Editor/6000.3.28f1"))
    parser.add_argument("--out", type=Path)
    args = parser.parse_args()
    root = args.root.resolve()
    apk = args.apk or root / "BatGizmoBuilds/darwinblobs/darwinblobs-1.1.0.apk"
    phone = args.phone or root / "PhoneAPKs/Darwins-Blobs.apk"
    previous = args.previous or root / "BatGizmoBuilds/darwinblobs/darwinblobs-1.0.2.apk"
    output = args.out or root / "BatGizmoBuilds/darwinblobs/review/living_apk.json"
    report = inspect(root, apk, phone, args.unity, previous)
    output.parent.mkdir(parents=True, exist_ok=True)
    output.write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    failed = [name for name, passed in report["checks"].items() if not passed]
    print(("PASS" if report["passed"] else "FAIL") + " Darwin living APK: " + ", ".join(failed))
    if "error" in report:
        print(report["error"])
    for name, evidence in report.get("shaders", {}).items():
        if not evidence["passed"]:
            print(name + ": " + evidence.get("error", "compiled-program evidence failed"))
    upgrade = report.get("upgrade_compatibility")
    if upgrade:
        print("UPGRADE " + upgrade["status"])
    print("REPORT " + str(output))
    raise SystemExit(0 if report["passed"] else 1)


if __name__ == "__main__":
    main()
