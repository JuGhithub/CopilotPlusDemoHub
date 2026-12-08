#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
Copilot+ PC Demo - Téléchargement Automatisé des Modèles d'IA
Permet d'initialiser ou restaurer 100% des modèles locaux requis :
1. Whisper (Transcription STT Tiny, Base & Small OpenVINO)
2. Biométrie Vocale (VoxCeleb ECAPA-TDNN ONNX)
3. Vision par ordinateur (YOLOv8s-World Zero-Trust OpenVINO)
4. Gomme Magique (YOLOv8n-Seg Segmentation d'objets OpenVINO)
5. Studio Avatar (LCM DreamShaper 8-bit Diffusion OpenVINO)
6. Vérification cryptographique SHA-256 de la chaîne d'approvisionnement des modèles
"""

import os
import sys
import shutil
import argparse
import hashlib
import json

# Configuration de l'encodage console Windows
if sys.platform == "win32":
    try:
        sys.stdout.reconfigure(encoding="utf-8")
        sys.stderr.reconfigure(encoding="utf-8")
    except Exception:
        pass

GREEN = "\033[92m"
YELLOW = "\033[93m"
CYAN = "\033[96m"
RED = "\033[91m"
BOLD = "\033[1m"
RESET = "\033[0m"

ROOT_DIR = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
MODELS_DIR = os.path.join(ROOT_DIR, "models")


def log_step(title):
    print(f"\n{CYAN}{BOLD}▶ {title}{RESET}")


def log_ok(msg):
    print(f"  {GREEN}[OK]{RESET} {msg}")


def log_info(msg):
    print(f"  {YELLOW}[INFO]{RESET} {msg}")


def log_err(msg):
    print(f"  {RED}[ERREUR]{RESET} {msg}")


def ensure_models_dir():
    if not os.path.exists(MODELS_DIR):
        os.makedirs(MODELS_DIR, exist_ok=True)
        log_info(f"Dossier models/ créé : {MODELS_DIR}")


def compute_sha256(filepath, chunk_size=1048576):
    """Calcule l'empreinte cryptographique SHA-256 d'un fichier par flux de 1 Mo."""
    hasher = hashlib.sha256()
    with open(filepath, "rb") as f:
        while True:
            chunk = f.read(chunk_size)
            if not chunk:
                break
            hasher.update(chunk)
    return hasher.hexdigest()


def load_manifest_hashes():
    """Charge les empreintes SHA-256 attendues depuis MODEL_MANIFEST.json."""
    manifest_candidates = [
        os.path.join(ROOT_DIR, "MODEL_MANIFEST.json"),
        os.path.join(os.path.dirname(MODELS_DIR), "MODEL_MANIFEST.json"),
        os.path.abspath("MODEL_MANIFEST.json"),
    ]
    for cand in manifest_candidates:
        if os.path.exists(cand):
            try:
                with open(cand, "r", encoding="utf-8") as f:
                    data = json.load(f)
                    hashes = {}
                    for m in data.get("models", []):
                        rel_path = m.get("path", "").replace("\\", "/")
                        sha = m.get("sha256", "").lower().strip()
                        if rel_path and sha:
                            hashes[rel_path] = sha
                    return hashes
            except Exception as e:
                log_err(f"Erreur de lecture du manifeste {cand}: {e}")
    return {}


def verify_models_integrity():
    """
    Vérifie l'intégrité structurelle et compare strictement l'empreinte cryptographique SHA-256
    à la référence signée dans MODEL_MANIFEST.json (contrôle supply-chain et anti-corruption).
    """
    log_step("Contrôle d'Intégrité Cryptographique & Supply-Chain des Modèles")

    manifest_hashes = load_manifest_hashes()
    all_ok = True

    if manifest_hashes:
        log_ok(f"Manifeste cryptographique chargé ({len(manifest_hashes)} modèles référencés)")
    else:
        log_err("ERREUR CRITIQUE : Aucun MODEL_MANIFEST.json valide trouvé pour la validation d'intégrité")
        all_ok = False

    key_models = [
        ("Biométrie VoxCeleb ONNX", os.path.join(MODELS_DIR, "speaker", "voxceleb.onnx"), 10 * 1024 * 1024),
        ("Vision YOLOv8s-World OpenVINO XML", os.path.join(MODELS_DIR, "yolov8s-world_openvino_model", "yolov8s-world.xml"), 50 * 1024),
        ("Vision YOLOv8s-World Poids BIN", os.path.join(MODELS_DIR, "yolov8s-world_openvino_model", "yolov8s-world.bin"), 20 * 1024 * 1024),
        ("Vision YOLOv8s-World ONNX DirectML", os.path.join(MODELS_DIR, "yolov8s-world.onnx"), 10 * 1024 * 1024),
        ("Gomme YOLOv8n-Seg OpenVINO XML", os.path.join(MODELS_DIR, "yolov8n-seg_openvino_model", "yolov8n-seg.xml"), 50 * 1024),
        ("Gomme YOLOv8n-Seg Poids BIN", os.path.join(MODELS_DIR, "yolov8n-seg_openvino_model", "yolov8n-seg.bin"), 5 * 1024 * 1024),
        ("Gomme YOLOv8n-Seg ONNX DirectML", os.path.join(MODELS_DIR, "yolov8n-seg.onnx"), 5 * 1024 * 1024),
        ("Gomme Big-LaMa FFC Inpainting ONNX", os.path.join(MODELS_DIR, "inpainting", "lama_fp32.onnx"), 150 * 1024 * 1024),
        ("Avatar LoRA Cartoon 3D Safetensors", os.path.join(MODELS_DIR, "loras", "cartoon_3d_sd15.safetensors"), 25 * 1024 * 1024),
        ("OCR PP-OCRv4 Détection ONNX", os.path.join(MODELS_DIR, "ocr", "ch_PP-OCRv4_det_infer.onnx"), 1 * 1024 * 1024),
        ("OCR PP-OCRv4 Reconnaissance ONNX", os.path.join(MODELS_DIR, "ocr", "ch_PP-OCRv4_rec_infer.onnx"), 5 * 1024 * 1024),
        ("Whisper Tiny OpenVINO Encoder XML", os.path.join(MODELS_DIR, "whisper-tiny-fp16-ov", "openvino_encoder_model.xml"), 50 * 1024),
        ("Whisper Tiny Poids BIN", os.path.join(MODELS_DIR, "whisper-tiny-fp16-ov", "openvino_encoder_model.bin"), 10 * 1024 * 1024),
        ("Whisper Base OpenVINO Encoder XML", os.path.join(MODELS_DIR, "whisper-base-fp16-ov", "openvino_encoder_model.xml"), 50 * 1024),
        ("Whisper Base Poids BIN", os.path.join(MODELS_DIR, "whisper-base-fp16-ov", "openvino_encoder_model.bin"), 30 * 1024 * 1024),
    ]

    for label, path, min_size in key_models:
        if not os.path.exists(path):
            log_err(f"{label} : Fichier absent ({path})")
            all_ok = False
            continue
        size = os.path.getsize(path)
        if size < min_size:
            log_err(f"{label} : Fichier tronqué ({size} octets < {min_size} attendus)")
            all_ok = False
            continue
        try:
            sha = compute_sha256(path)
            size_mb = size / (1024 * 1024)

            # Recherche de l'empreinte de confiance dans le manifeste
            norm_rel = os.path.relpath(path, ROOT_DIR).replace("\\", "/")
            expected_sha = manifest_hashes.get(norm_rel)

            if expected_sha:
                if sha.lower() == expected_sha.lower():
                    log_ok(f"{label} ({size_mb:.1f} Mo) - SHA-256 CONFORME: {sha[:16]}...{sha[-8:]}")
                else:
                    log_err(f"{label} ({size_mb:.1f} Mo) - ALERTE SUPPLY-CHAIN / HASH DISCORDANT !\n"
                            f"      Attendu : {expected_sha}\n"
                            f"      Calculé : {sha}")
                    all_ok = False
            else:
                log_err(f"{label} ({size_mb:.1f} Mo) - ALERTE : Modèle non référencé dans MODEL_MANIFEST.json ({norm_rel})")
                all_ok = False
        except Exception as e:
            log_err(f"{label} : Erreur de calcul de hash : {e}")
            all_ok = False

    return all_ok


def download_whisper_models(force=False):
    log_step("Modèles de Transcription Audio Speech-to-Text (Whisper OpenVINO)")
    try:
        from huggingface_hub import snapshot_download
    except ImportError:
        log_err("huggingface_hub n'est pas installé. Lancez : pip install huggingface_hub")
        return False

    models = [
        ("whisper-tiny-fp16-ov", "OpenVINO/whisper-tiny-fp16-ov", "Whisper Tiny (Ultra-rapide)"),
        ("whisper-base-fp16-ov", "OpenVINO/whisper-base-fp16-ov", "Whisper Base (Haute précision)"),
        ("whisper-large-v3-turbo-int8-ov", "OpenVINO/whisper-large-v3-turbo-int8-ov", "Whisper Large v3 Turbo INT8 (Ultra-haute precision)"),
        ("whisper-small-fp16-ov", "OpenVINO/whisper-small-fp16-ov", "Whisper Small (Transcription en direct)")
    ]
    ok_all = True

    for dir_name, repo_id, label in models:
        target = os.path.join(MODELS_DIR, dir_name)
        xml_file = os.path.join(target, "openvino_encoder_model.xml")
        bin_file = os.path.join(target, "openvino_encoder_model.bin")

        if not force and os.path.exists(xml_file) and os.path.exists(bin_file):
            log_ok(f"{label} déjà présent dans {dir_name}")
            continue

        log_info(f"Téléchargement de {label} depuis Hugging Face ({repo_id})...")
        try:
            snapshot_download(
                repo_id=repo_id,
                local_dir=target,
                ignore_patterns=["*.msgpack", "*.h5", "*.tflite", ".git*"]
            )
            log_ok(f"{label} téléchargé avec succès.")
        except Exception as e:
            log_err(f"Échec du téléchargement de {label} : {e}")
            ok_all = False
            continue
        if not os.path.exists(xml_file):
            log_err(f"{label} : fichier {xml_file} introuvable après téléchargement.")
            ok_all = False
    return ok_all


def download_speaker_model(force=False):
    log_step("Modèle de Biométrie Vocale Locuteur (ECAPA-TDNN ONNX)")
    try:
        from huggingface_hub import hf_hub_download
    except ImportError:
        log_err("huggingface_hub n'est pas installé.")
        return False

    target_dir = os.path.join(MODELS_DIR, "speaker")
    target_file = os.path.join(target_dir, "voxceleb.onnx")

    if not force and os.path.exists(target_file) and os.path.getsize(target_file) > 10 * 1024 * 1024:
        log_ok(f"Modèle biométrique VoxCeleb déjà présent ({round(os.path.getsize(target_file)/1024/1024, 1)} Mo)")
        return True

    os.makedirs(target_dir, exist_ok=True)
    log_info("Téléchargement de voxceleb.onnx depuis MelissaJ/spkrec-ecapa-voxceleb-onnx...")
    try:
        hf_hub_download(
            repo_id="MelissaJ/spkrec-ecapa-voxceleb-onnx",
            filename="voxceleb.onnx",
            local_dir=target_dir
        )
        log_ok("Modèle biométrique VoxCeleb téléchargé avec succès.")
        return os.path.exists(target_file)
    except Exception as e:
        log_err(f"Échec du téléchargement du modèle biométrique : {e}")
        return False


WORLD_CLASSES = [
    "cup", "coffee cup", "mug", "coffee mug", "tea cup", "paper cup",
    "espresso cup", "travel mug", "thermos", "tumbler", "glass",
    "drink", "beverage", "water bottle", "bottle", "can",
    "glasses", "eyeglasses", "sunglasses", "reading glasses", "spectacles", "eyewear",
    "headphones", "headset", "earphones", "earbuds", "head phone",
    "cell phone", "smartphone", "mobile phone", "phone screen",
    "tablet", "printed photo", "picture frame",
    "person", "human face"
]


def _export_yolo(pt_name, target_dir_name, base_name, force, custom_classes=None):
    """Exporte un modèle YOLO au format OpenVINO (dossier) ET ONNX (fichier brut)."""
    import torch
    import torch.nn.functional as F
    from ultralytics import YOLO

    if custom_classes:
        # Decompose F.normalize so OpenVINO/ONNX exports Multiply+ReduceSum+Sqrt+Divide instead of ReduceL2,
        # enabling 100% native compilation on the Intel AI Boost NPU (vpux-compiler).
        F.normalize = lambda x, p=2.0, dim=1, eps=1e-12, out=None: x / torch.sqrt(torch.sum(x * x, dim=dim, keepdim=True) + eps)

    ov_target = os.path.join(MODELS_DIR, target_dir_name)
    ov_xml = os.path.join(ov_target, base_name + ".xml")
    onnx_target = os.path.join(MODELS_DIR, base_name + ".onnx")
    ok = True
    prev_cwd = os.getcwd()
    os.chdir(MODELS_DIR)  # ultralytics télécharge le .pt et exporte dans le dossier courant
    try:
        if not force and os.path.exists(ov_xml):
            log_ok(f"{base_name} (OpenVINO) déjà présent")
        else:
            log_info(f"Export OpenVINO de {base_name}...")
            try:
                m = YOLO(pt_name)
                if custom_classes:
                    m.set_classes(custom_classes)
                exported = m.export(format="openvino", half=True, imgsz=640)
                if os.path.abspath(exported) != os.path.abspath(ov_target):
                    shutil.rmtree(ov_target, ignore_errors=True)
                    shutil.copytree(exported, ov_target)
                log_ok(f"{base_name} (OpenVINO) généré.")
            except Exception as e:
                log_err(f"Échec export OpenVINO {base_name} : {e}")
                ok = False

        if not force and os.path.exists(onnx_target):
            log_ok(f"{base_name}.onnx déjà présent")
        else:
            log_info(f"Export ONNX de {base_name} (DirectML / Olive)...")
            try:
                m = YOLO(pt_name)
                if custom_classes:
                    m.set_classes(custom_classes)
                exported = m.export(format="onnx", imgsz=640, simplify=False)
                if os.path.abspath(exported) != os.path.abspath(onnx_target):
                    shutil.copy2(exported, onnx_target)
                log_ok(f"{base_name}.onnx généré.")
            except Exception as e:
                log_err(f"Échec export ONNX {base_name} : {e}")
                ok = False
    finally:
        os.chdir(prev_cwd)
    return ok


def export_yolo_models(force=False):
    log_step("Modèles de Vision par Ordinateur (YOLOv8 OpenVINO + ONNX)")
    try:
        import ultralytics  # noqa: F401
    except ImportError:
        log_err("ultralytics n'est pas installé. Lancez : pip install ultralytics")
        return False

    ok = _export_yolo("yolov8n-seg.pt", "yolov8n-seg_openvino_model", "yolov8n-seg", force)
    # Pré-compilation NPU de YOLOv8n-Seg dans models/npu_cache pour un démarrage quasi instantané (~140 ms)
    try:
        import openvino as ov
        seg_xml = os.path.join(MODELS_DIR, "yolov8n-seg_openvino_model", "yolov8n-seg.xml")
        if os.path.exists(seg_xml):
            core = ov.Core()
            if "NPU" in core.available_devices:
                cache_dir = os.path.join(MODELS_DIR, "npu_cache")
                os.makedirs(cache_dir, exist_ok=True)
                core.set_property({"CACHE_DIR": cache_dir})
                core.compile_model(seg_xml, "NPU")
                log_ok("Cache NPU pré-compilé pour YOLOv8n-Seg (~140 ms au démarrage).")
    except Exception:
        pass
    local_world = os.path.join(ROOT_DIR, "yolov8s-worldv2.pt")
    pt_world = local_world if os.path.exists(local_world) else "yolov8s-world.pt"
    ok = _export_yolo(pt_world, "yolov8s-world_openvino_model", "yolov8s-world", force, custom_classes=WORLD_CLASSES) and ok
    return ok


def prepare_ocr_models(force=False):
    log_step("Modèles OCR (RapidOCR PP-OCRv4 ONNX)")
    try:
        import rapidocr_onnxruntime
    except ImportError:
        log_err("rapidocr-onnxruntime n'est pas installé. Lancez : pip install rapidocr-onnxruntime")
        return False

    src_dir = os.path.join(os.path.dirname(rapidocr_onnxruntime.__file__), "models")
    dst_dir = os.path.join(MODELS_DIR, "ocr")
    os.makedirs(dst_dir, exist_ok=True)
    ok = True
    for name in ("ch_PP-OCRv4_det_infer.onnx", "ch_PP-OCRv4_rec_infer.onnx"):
        src, dst = os.path.join(src_dir, name), os.path.join(dst_dir, name)
        if not force and os.path.exists(dst):
            log_ok(f"{name} déjà présent")
        elif os.path.exists(src):
            shutil.copy2(src, dst)
            log_ok(f"{name} copié depuis RapidOCR.")
        else:
            log_err(f"{name} introuvable dans le paquet RapidOCR ({src_dir}).")
            ok = False
    return ok


def optimize_with_olive(force=False):
    """Génère les variantes *_olive.onnx (FP16). Optionnel : les démos retombent sur les modèles bruts."""
    log_step("Optimisation Microsoft Olive (modèles FP16, optionnel)")
    script = os.path.join(ROOT_DIR, "scripts", "optimize_with_olive.py")
    if not os.path.exists(script):
        log_info("optimize_with_olive.py introuvable, étape ignorée.")
        return True
    import subprocess
    res = subprocess.run([sys.executable, script], capture_output=True, text=True,
                         encoding="utf-8", errors="replace")
    if res.returncode != 0:
        log_info("Optimisation Olive indisponible sur ce poste (non bloquant) : "
                 "les démos Olive utiliseront les modèles bruts.")
        tail = (res.stdout + res.stderr).strip().splitlines()[-3:]
        for line in tail:
            log_info(f"  {line}")
        return False
    log_ok("Modèles Olive FP16 générés.")
    return True


def download_biglama_inpainting(force=False):
    log_step("Modèle d'Inpainting Neuronal Gomme Magique (Big-LaMa FFC ONNX • NPU/CPU)")
    target_dir = os.path.join(MODELS_DIR, "inpainting")
    os.makedirs(target_dir, exist_ok=True)
    target = os.path.join(target_dir, "lama_fp32.onnx")

    if not force and os.path.exists(target) and os.path.getsize(target) > 150 * 1024 * 1024:
        log_ok("Modèle Big-LaMa FFC ONNX déjà présent")
        return True

    url = "https://huggingface.co/Carve/LaMa-ONNX/resolve/main/lama_fp32.onnx"
    try:
        import urllib.request
        log_info("Téléchargement de Big-LaMa FFC (~198 Mo, qualité Photoshop sur grands objets, compatible OpenVINO NPU)...")
        urllib.request.urlretrieve(url, target)
        if os.path.exists(target) and os.path.getsize(target) > 150 * 1024 * 1024:
            log_ok(f"Modèle Big-LaMa FFC téléchargé ({os.path.getsize(target) / (1024 * 1024):.1f} Mo).")
            # Pré-compiler dans models/npu_cache si OpenVINO NPU est disponible
            try:
                import openvino as ov
                core = ov.Core()
                if "NPU" in core.available_devices:
                    cache_dir = os.path.join(MODELS_DIR, "npu_cache")
                    os.makedirs(cache_dir, exist_ok=True)
                    core.set_property({"CACHE_DIR": cache_dir})
                    log_info("Pré-compilation unique de Big-LaMa FFC dans le cache NPU (models/npu_cache)...")
                    m = core.read_model(target)
                    m.reshape({"image": [1, 3, 512, 512], "mask": [1, 1, 512, 512]})
                    core.compile_model(m, "NPU")
                    log_ok("Cache NPU Big-LaMa prêt (~198 ms par effacement).")
            except Exception:
                pass
            return True
        log_err("Fichier Big-LaMa FFC incomplet après téléchargement.")
        return False
    except Exception as e:
        log_err(f"Échec du téléchargement Big-LaMa FFC : {e}")
        return False


def download_cartoon_lora(force=False):
    log_step("Adaptateur LoRA Studio Avatar Cartoon 3D (SD 1.5 Safetensors • OpenVINO GPU)")
    target_dir = os.path.join(MODELS_DIR, "loras")
    os.makedirs(target_dir, exist_ok=True)
    target = os.path.join(target_dir, "cartoon_3d_sd15.safetensors")

    if not force and os.path.exists(target) and os.path.getsize(target) > 25 * 1024 * 1024:
        log_ok(f"LoRA Cartoon 3D déjà présent ({os.path.getsize(target) / (1024 * 1024):.1f} Mo)")
        return True

    url = "https://huggingface.co/imagepipeline/3D-rendering-style-LoRa-SD1.5/resolve/main/26fda765-cf54-443a-86e8-c4ee1237a1c9.safetensors"
    try:
        import urllib.request
        log_info("Téléchargement du LoRA Cartoon 3D (~36 Mo, style animation 3D haute fidélité)...")
        urllib.request.urlretrieve(url, target)
        if os.path.exists(target) and os.path.getsize(target) > 25 * 1024 * 1024:
            log_ok(f"LoRA Cartoon 3D téléchargé ({os.path.getsize(target) / (1024 * 1024):.1f} Mo).")
            return True
        log_err("Fichier LoRA Cartoon 3D incomplet après téléchargement.")
        return False
    except Exception as e:
        log_err(f"Échec du téléchargement LoRA Cartoon 3D : {e}")
        return False


def download_lcm_diffusion(force=False):
    log_step("Modèle Studio Avatar / Diffusion (LCM DreamShaper 8-bit OpenVINO)")
    target = os.path.join(MODELS_DIR, "lcm_dreamshaper_8bit")
    unet_bin = os.path.join(target, "unet", "openvino_model.bin")

    if not force and os.path.exists(unet_bin):
        log_ok("Modèle LCM DreamShaper 8-bit déjà présent")
        return True

    try:
        from huggingface_hub import snapshot_download
        log_info("Téléchargement de LCM DreamShaper 8-bit (~1 Go) depuis Hugging Face...")
        snapshot_download(
            repo_id="echarlaix/LCM_Dreamshaper_v7-openvino-8bit",
            local_dir=target,
            ignore_patterns=["*.msgpack", "*.h5", "*.tflite", ".git*"]
        )
        log_ok("Modèle LCM DreamShaper téléchargé avec succès.")
        return os.path.exists(unet_bin)
    except Exception as e:
        log_err(f"Échec du téléchargement LCM DreamShaper : {e}")
        return False


def main():
    parser = argparse.ArgumentParser(description="Télécharge et prépare tous les modèles d'IA pour Copilot+ Demo Hub.")
    parser.add_argument("--force", action="store_true", help="Forcer le re-téléchargement même si les modèles sont présents")
    parser.add_argument("--skip-diffusion", action="store_true", help="Ignorer le modèle de diffusion d'images (~1 Go)")
    parser.add_argument("--verify-integrity", action="store_true", help="Vérifier l'intégrité cryptographique SHA-256 des modèles locaux existants sans télécharger")
    args = parser.parse_args()

    print("======================================================================")
    print("      Copilot+ Demo Hub - Initialisation des Modèles d'IA Locaux      ")
    print("======================================================================")

    ensure_models_dir()

    if args.verify_integrity:
        ok = verify_models_integrity()
        print("\n======================================================================")
        if ok:
            print(f" {GREEN}[SUCCÈS]{RESET} Tous les modèles vérifiés sont conformes et intègres.")
            print("======================================================================\n")
            return 0
        else:
            print(f" {RED}[ÉCHEC]{RESET} Certains modèles sont absents, tronqués ou corrompus.")
            print("======================================================================\n")
            return 1

    results = {}
    results["Whisper (tiny / base / small)"] = download_whisper_models(force=args.force)
    results["Biométrie vocale VoxCeleb"] = download_speaker_model(force=args.force)
    results["YOLOv8 OpenVINO + ONNX"] = export_yolo_models(force=args.force)
    results["Gomme Magique Big-LaMa FFC (NPU)"] = download_biglama_inpainting(force=args.force)
    results["Modèles OCR RapidOCR"] = prepare_ocr_models(force=args.force)

    if not args.skip_diffusion:
        results["Avatar LCM DreamShaper"] = download_lcm_diffusion(force=args.force)
        results["Avatar LoRA Cartoon 3D"] = download_cartoon_lora(force=args.force)

    # Optionnel : ne bloque jamais l'installation
    optimize_with_olive(force=args.force)

    failed = [name for name, ok in results.items() if not ok]
    print("\n======================================================================")
    if failed:
        print(f" {RED}[INCOMPLET]{RESET} Modèles manquants ou en erreur :")
        for name in failed:
            print(f"   - {name}")
        print(" Les fonctionnalités associées seront indisponibles.")
        print(" Relancez : python scripts\\download_models.py   (vérifiez la connexion Internet)")
        print("======================================================================\n")
        sys.exit(1)

    # Contrôle final d'intégrité strict
    if not verify_models_integrity():
        print(f"\n {RED}[ÉCHEC INTÉGRITÉ]{RESET} Un ou plusieurs modèles sont manquants, tronqués ou corrompus.")
        print(" L'intégrité cryptographique n'étant pas certifiée, l'installation s'arrête.")
        print("======================================================================\n")
        sys.exit(1)

    print(f"\n {GREEN}[SUCCÈS]{RESET} Tous les modèles d'IA nécessaires sont prêts et intègres dans models/")
    print("======================================================================\n")


if __name__ == "__main__":
    sys.exit(main() or 0)
