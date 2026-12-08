import argparse
import base64
import json
import os
import sys
import threading
import time
import numpy as np
from PIL import Image
ov = None
ovg = None
if "webcam_stream" not in sys.argv:
    try:
        import openvino as ov
        import openvino_genai as ovg
    except ImportError:
        ov = None
        ovg = None

LORA_ALPHA = 0.90


def analyze_subject(image_path: str, raw_img: Image.Image, requested_gender: str = "auto"):
    """Detect subject gender (when auto) and light facial stubble so Cartoon 3D preserves authentic likeness."""
    name_lower = os.path.basename(image_path).lower()
    gender = requested_gender if requested_gender in ("male", "female") else None
    if gender is None:
        if any(k in name_lower for k in ["homme", "man", "male", "garcon", "boy", "guy", "mr", "sir"]):
            gender = "male"
        elif any(k in name_lower for k in ["femme", "woman", "female", "fille", "girl", "lady", "mme", "madame"]):
            gender = "female"

    has_stubble = False
    try:
        import cv2
        arr = np.array(raw_img.convert("RGB"))
        h, w, _ = arr.shape
        chin = arr[int(h * 0.55):int(h * 0.80), int(w * 0.35):int(w * 0.65)]
        gray_chin = cv2.cvtColor(chin, cv2.COLOR_RGB2GRAY)
        lap_chin = float(cv2.Laplacian(gray_chin, cv2.CV_64F).var())

        cheek = arr[int(h * 0.40):int(h * 0.55), int(w * 0.25):int(w * 0.40)]
        gray_cheek = cv2.cvtColor(cheek, cv2.COLOR_RGB2GRAY)
        lap_cheek = float(cv2.Laplacian(gray_cheek, cv2.CV_64F).var())

        ratio = lap_chin / (lap_cheek + 1e-5)
        if ratio >= 1.8 or lap_chin > 750:
            has_stubble = True
        if gender is None:
            gender = "male" if (ratio >= 2.0 or lap_chin > 900) else "female"
    except Exception:
        if gender is None:
            gender = "male"

    if gender != "male":
        has_stubble = False
    return gender, has_stubble


def build_cartoon_prompt(gender: str, has_stubble: bool) -> str:
    """Build universal, attribute-neutral Cartoon 3D portrait prompt preserving original hair, clothes and identity."""
    if gender == "female":
        return (
            "stylized 3d cartoon animated movie character portrait of a friendly smiling woman, "
            "3d animation studio feature film render, big expressive glossy eyes, smooth 3d stylized skin, "
            "sculpted 3d hair, preserving natural hair color, exact same outfit and background, "
            "soft cinematic studio lighting, high quality 3d animation"
        )
    stubble_clause = "natural light stubble, " if has_stubble else ""
    return (
        "stylized 3d cartoon animated movie character portrait of a friendly smiling man, "
        "3d animation studio feature film render, big expressive glossy eyes, smooth 3d stylized skin, "
        f"sculpted 3d hair, preserving natural hair color, {stubble_clause}"
        "exact same outfit and background, soft cinematic studio lighting, high quality 3d animation"
    )


def find_model_dir(base_dir: str, model_name: str = "lcm_dreamshaper_static"):
    cur = base_dir
    for _ in range(7):
        cand = os.path.abspath(os.path.join(cur, "models", model_name))
        if os.path.isdir(cand) and os.path.exists(os.path.join(cand, "model_index.json")):
            return cand
        parent = os.path.dirname(cur)
        if parent == cur:
            break
        cur = parent
    return None


def find_cartoon_lora(base_dir: str):
    cur = base_dir
    for _ in range(7):
        for fname in ("cartoon_3d_sd15.safetensors", "pixar_3d_sd15.safetensors"):
            cand = os.path.abspath(os.path.join(cur, "models", "loras", fname))
            if os.path.isfile(cand):
                return cand
        parent = os.path.dirname(cur)
        if parent == cur:
            break
        cur = parent
    return None


def crop_center_square(img: Image.Image) -> Image.Image:
    w, h = img.size
    min_dim = min(w, h)
    left = (w - min_dim) // 2
    top = (h - min_dim) // 2
    return img.crop((left, top, left + min_dim, top + min_dim))


_PIPE_CACHE = {}
_PIPE_LOCK = threading.Lock()


def load_pipeline(script_dir: str, requested_device: str = "GPU", explicit_model_dir: str = None):
    """Load and cache OpenVINO Image2ImagePipeline with Cartoon 3D LoRA adapter."""
    if ovg is None or ov is None:
        is_arm = (
            os.environ.get("PROCESSOR_ARCHITECTURE") == "ARM64"
            or "ARM" in os.environ.get("PROCESSOR_IDENTIFIER", "")
        )
        err_msg = (
            "OpenVINO GenAI n'est pas disponible sous Windows ARM64 (Snapdragon X)."
            if is_arm
            else "OpenVINO GenAI non installé."
        )
        raise RuntimeError(err_msg)

    lora_path = find_cartoon_lora(script_dir)
    # LoRA dynamique OpenVINO GenAI tourne optimalement sur GPU Intel Arc (~0.87s) ou CPU (NPU ne supporte pas les graphes LoRA dynamiques INT8)
    dev_req = (requested_device or "GPU").upper()
    if dev_req == "NPU" and lora_path:
        dev_req = "GPU"

    model_path = explicit_model_dir
    if not model_path or not os.path.exists(model_path):
        # Privilégier lcm_dreamshaper_static (shapes 512x512 figées = cache GPU rapide et 0.87s par image)
        model_path = find_model_dir(script_dir, "lcm_dreamshaper_static") or find_model_dir(script_dir, "lcm_dreamshaper_8bit")

    if not model_path or not os.path.exists(model_path):
        raise RuntimeError("Modèle LCM introuvable (lcm_dreamshaper_static ou lcm_dreamshaper_8bit).")

    cache_key = (model_path, lora_path or "", dev_req)
    with _PIPE_LOCK:
        if cache_key in _PIPE_CACHE:
            pipe, eff_dev, has_lora = _PIPE_CACHE[cache_key]
            return pipe, eff_dev, has_lora, 0

        t0 = time.perf_counter()
        models_root = os.path.dirname(model_path)
        gpu_cache_dir = os.path.abspath(os.path.join(models_root, "gpu_cache"))
        os.makedirs(gpu_cache_dir, exist_ok=True)

        candidates = ["CPU"] if dev_req == "CPU" else ["GPU", "CPU"]
        last_err = None
        for dev in candidates:
            try:
                kwargs = {}
                if dev == "GPU":
                    kwargs["CACHE_DIR"] = gpu_cache_dir
                if lora_path:
                    adapter = ovg.Adapter(lora_path)
                    kwargs["adapters"] = ovg.AdapterConfig(adapter, LORA_ALPHA, ovg.AdapterConfig.Mode.MODE_AUTO)
                pipe = ovg.Image2ImagePipeline(model_path, dev, **kwargs)
                load_ms = int((time.perf_counter() - t0) * 1000)
                _PIPE_CACHE[cache_key] = (pipe, dev, bool(lora_path))
                return pipe, dev, bool(lora_path), load_ms
            except Exception as e:
                last_err = e
                continue

        raise RuntimeError(f"Échec de chargement du pipeline Cartoon 3D : {last_err}")


def warmup_pipeline(pipe):
    """Run a 1-step dummy inference once to JIT-compile GPU LoRA kernels in the background."""
    with _PIPE_LOCK:
        try:
            dummy = np.full((1, 512, 512, 3), 128, dtype=np.uint8)
            _ = pipe.generate(
                prompt="3d cartoon portrait",
                image=ov.Tensor(dummy),
                strength=0.2,
                num_inference_steps=2,
                guidance_scale=1.5,
                rng_seed=42,
            )
        except Exception:
            pass


def generate_cartoon_avatar(
    script_dir: str,
    image_path: str,
    output_path: str,
    gender: str = "auto",
    strength: float = 0.55,
    steps: int = 6,
    guidance: float = 1.8,
    seed: int = 42,
    device: str = "GPU",
    explicit_model_dir: str = None,
    emit_progress: bool = False,
):
    inp_img_path = os.path.abspath(image_path)
    if not os.path.exists(inp_img_path):
        return {"type": "error", "message": f"Image source introuvable : {inp_img_path}"}

    out_img_path = os.path.abspath(output_path)
    os.makedirs(os.path.dirname(out_img_path), exist_ok=True)

    raw_img = Image.open(inp_img_path).convert("RGB")
    square_img = crop_center_square(raw_img)
    resized_img = square_img.resize((512, 512), Image.Resampling.LANCZOS)
    input_tensor = ov.Tensor(np.array(resized_img)[None])

    if emit_progress:
        print(json.dumps({"type": "loading", "device": device, "model": "LCM + LoRA Cartoon 3D"}), flush=True)

    pipe, eff_device, has_lora, load_ms = load_pipeline(script_dir, device, explicit_model_dir)

    effective_gender, has_stubble = analyze_subject(inp_img_path, raw_img, gender)
    prompt = build_cartoon_prompt(effective_gender, has_stubble)

    if emit_progress:
        print(
            json.dumps(
                {
                    "type": "generating",
                    "style": "cartoon",
                    "gender": effective_gender,
                    "device": eff_device,
                    "load_time_ms": load_ms,
                    "strength": round(float(strength), 2),
                    "steps": int(steps),
                }
            ),
            flush=True,
        )

    with _PIPE_LOCK:
        t_gen_start = time.perf_counter()
        res = pipe.generate(
            prompt=prompt,
            image=input_tensor,
            strength=float(strength),
            num_inference_steps=int(steps),
            guidance_scale=float(guidance),
            rng_seed=int(seed),
        )
        infer_ms = int((time.perf_counter() - t_gen_start) * 1000)
        out_arr = res.data[0].copy()

    out_img = Image.fromarray(out_arr)
    out_img.save(out_img_path, quality=95)

    return {
        "type": "complete",
        "output": out_img_path,
        "device": eff_device,
        "style": "cartoon",
        "model": "LCM DreamShaper + LoRA Cartoon 3D" if has_lora else "LCM DreamShaper",
        "gender": effective_gender,
        "load_time_ms": load_ms,
        "infer_time_ms": infer_ms,
        "steps": int(steps),
        "strength": round(float(strength), 2),
        "seed": int(seed),
    }


def run_webcam_stream():
    """Stream live mirrored webcam frames as base64 JPEGs and capture full-res photo on demand."""
    try:
        import cv2
    except ImportError:
        print(json.dumps({"type": "error", "message": "OpenCV (cv2) non installé."}, ensure_ascii=False), flush=True)
        sys.exit(1)

    cap = None
    first_frame = None
    backends = []
    if hasattr(cv2, "CAP_MSMF"):
        backends.append(cv2.CAP_MSMF)
    if hasattr(cv2, "CAP_DSHOW"):
        backends.append(cv2.CAP_DSHOW)
    backends.append(cv2.CAP_ANY)

    for idx in (0, 1):
        for api in backends:
            try:
                c = cv2.VideoCapture(idx, api)
                if not c or not c.isOpened():
                    if c:
                        c.release()
                    continue
                c.set(cv2.CAP_PROP_FRAME_WIDTH, 1280)
                c.set(cv2.CAP_PROP_FRAME_HEIGHT, 720)
                ok = False
                frm = None
                for _ in range(5):
                    ok, frm = c.read()
                    if ok and frm is not None and frm.size > 0:
                        break
                    time.sleep(0.05)
                if ok and frm is not None and frm.size > 0:
                    cap = c
                    first_frame = frm
                    break
                c.release()
            except Exception:
                pass
        if cap is not None:
            break

    if cap is None or first_frame is None:
        print(
            json.dumps(
                {
                    "type": "error",
                    "message": "Aucune webcam détectée ou caméra déjà utilisée par une autre application.",
                },
                ensure_ascii=False,
            ),
            flush=True,
        )
        sys.exit(1)

    stop_evt = threading.Event()
    capture_state = {"path": None}
    state_lock = threading.Lock()

    def _stdin_reader():
        try:
            for raw in sys.stdin:
                cmd = raw.lstrip("\ufeff").strip()
                if not cmd:
                    continue
                if cmd in ("quit", "exit", "stop"):
                    stop_evt.set()
                    break
                if cmd.startswith("capture:"):
                    out_p = cmd[len("capture:"):].strip()
                    with state_lock:
                        capture_state["path"] = out_p
                    break
        except Exception:
            stop_evt.set()

    threading.Thread(target=_stdin_reader, daemon=True).start()

    h, w = first_frame.shape[:2]
    print(json.dumps({"type": "webcam_ready", "width": int(w), "height": int(h)}, ensure_ascii=False), flush=True)

    last_frame = cv2.flip(first_frame, 1)
    try:
        while not stop_evt.is_set():
            ok, frame = cap.read()
            if ok and frame is not None and frame.size > 0:
                last_frame = cv2.flip(frame, 1)

            with state_lock:
                cap_path = capture_state["path"]

            if cap_path:
                out_abs = os.path.abspath(cap_path)
                os.makedirs(os.path.dirname(out_abs), exist_ok=True)
                cv2.imwrite(out_abs, last_frame, [int(cv2.IMWRITE_JPEG_QUALITY), 95])
                print(json.dumps({"type": "captured", "path": out_abs}, ensure_ascii=False), flush=True)
                break

            # Preview frame resized to max 640px for silky-smooth WPF rendering
            ph, pw = last_frame.shape[:2]
            if pw > 640:
                scale = 640.0 / pw
                prev = cv2.resize(last_frame, (640, int(ph * scale)), interpolation=cv2.INTER_AREA)
            else:
                prev = last_frame
            ok_enc, buf = cv2.imencode(".jpg", prev, [int(cv2.IMWRITE_JPEG_QUALITY), 80])
            if ok_enc:
                b64 = base64.b64encode(buf.tobytes()).decode("ascii")
                print(json.dumps({"type": "frame", "jpeg_b64": b64}), flush=True)

            time.sleep(0.055)
    finally:
        try:
            cap.release()
        except Exception:
            pass


def main():
    parser = argparse.ArgumentParser(description="Copilot+ AI Cartoon 3D Avatar Stylization Service (OpenVINO)")
    parser.add_argument("--action", default="generate", choices=["generate", "daemon", "webcam_stream"], help="Action mode")
    parser.add_argument("--image", default="", help="Input portrait image path")
    parser.add_argument("--output", default="", help="Output image destination path")
    parser.add_argument("--style", default="cartoon", help="Style preset (Cartoon 3D signature mode)")
    parser.add_argument("--gender", default="auto", choices=["auto", "male", "female"], help="Subject gender guidance")
    parser.add_argument("--strength", type=float, default=0.55, help="Cartoon 3D transformation strength (0.40 to 0.70)")
    parser.add_argument("--steps", type=int, default=6, help="Inference steps (default: 6 for crisp Cartoon 3D)")
    parser.add_argument("--guidance", type=float, default=1.8, help="Guidance scale (default: 1.8)")
    parser.add_argument("--seed", type=int, default=42, help="Random seed for variations")
    parser.add_argument("--device", default="GPU", choices=["NPU", "GPU", "CPU"], help="Target compute silicon")
    parser.add_argument("--model_dir", default=None, help="Explicit path to LCM model")
    args = parser.parse_args()

    sys.stdout.reconfigure(encoding="utf-8")
    try:
        sys.stdin.reconfigure(encoding="utf-8-sig")
    except Exception:
        pass
    script_dir = os.path.dirname(os.path.abspath(__file__))

    if args.action == "webcam_stream":
        run_webcam_stream()
        return

    if args.action == "daemon":
        try:
            pipe, eff_dev, has_lora, load_ms = load_pipeline(script_dir, args.device, args.model_dir)
            print(
                json.dumps(
                    {
                        "type": "ready",
                        "device": eff_dev,
                        "has_lora": has_lora,
                        "load_time_ms": load_ms,
                    },
                    ensure_ascii=False,
                ),
                flush=True,
            )
            # Préchauffage silencieux (1 passe) des kernels GPU LoRA en arrière-plan pour des rendus en ~0.9 s
            if eff_dev == "GPU":
                threading.Thread(target=warmup_pipeline, args=(pipe,), daemon=True).start()
        except Exception as ex:
            print(json.dumps({"type": "error", "message": str(ex)}, ensure_ascii=False), flush=True)
            sys.exit(1)

        for line in sys.stdin:
            line = line.lstrip("\ufeff").strip()
            if not line:
                continue
            if line in ("quit", "exit"):
                break
            try:
                req = json.loads(line)
                res = generate_cartoon_avatar(
                    script_dir=script_dir,
                    image_path=req.get("image", ""),
                    output_path=req.get("output", ""),
                    gender=req.get("gender", "auto"),
                    strength=float(req.get("strength", 0.55)),
                    steps=int(req.get("steps", 6)),
                    guidance=float(req.get("guidance", 1.8)),
                    seed=int(req.get("seed", 42)),
                    device=req.get("device", args.device),
                    explicit_model_dir=args.model_dir,
                    emit_progress=False,
                )
                print(json.dumps(res, ensure_ascii=False), flush=True)
            except Exception as ex:
                print(json.dumps({"type": "error", "message": str(ex)}, ensure_ascii=False), flush=True)
        return

    if not args.image or not args.output:
        print(json.dumps({"type": "error", "message": "--image et --output requis."}, ensure_ascii=False), flush=True)
        sys.exit(1)

    try:
        res = generate_cartoon_avatar(
            script_dir=script_dir,
            image_path=args.image,
            output_path=args.output,
            gender=args.gender,
            strength=args.strength,
            steps=args.steps,
            guidance=args.guidance,
            seed=args.seed,
            device=args.device,
            explicit_model_dir=args.model_dir,
            emit_progress=True,
        )
        print(json.dumps(res, ensure_ascii=False), flush=True)
        if res.get("type") == "error":
            sys.exit(1)
    except Exception as ex:
        print(json.dumps({"type": "error", "message": str(ex)}, ensure_ascii=False), flush=True)
        sys.exit(1)


if __name__ == "__main__":
    main()
