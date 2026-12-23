# Usage : python trellis1.py <nom> <simplification> <vue1> [vue2 ...]
import shutil, sys, time
import huggingface_hub
from gradio_client import Client, handle_file
t0 = time.time()
nom, simp, vues = sys.argv[1], float(sys.argv[2]), sys.argv[3:]
try:
    c = Client("trellis-community/TRELLIS", token=huggingface_hub.get_token(), verbose=False)
    c.predict(api_name="/start_session")
    c.predict(api_name="/lambda_1" if len(vues) > 1 else "/lambda")
    pre = c.predict(images=[{"image": handle_file(v), "caption": None} for v in vues], api_name="/preprocess_images")
    chemins = [(p["image"]["path"] if isinstance(p["image"], dict) else p["image"]) for p in pre]
    for i, p in enumerate(chemins):
        shutil.copy(p, f"{nom}_entree_{i}.png")
    print("pretraite", len(chemins), round(time.time() - t0), "s", flush=True)
    out = c.predict(image=handle_file(chemins[0]), multiimages=[{"image": handle_file(p), "caption": None} for p in chemins],
        seed=7, ss_guidance_strength=7.5, ss_sampling_steps=12, slat_guidance_strength=3.0, slat_sampling_steps=12,
        multiimage_algo="stochastic", mesh_simplify=simp, texture_size=2048, api_name="/generate_and_extract_glb")
    glb = out[2] if isinstance(out[2], str) else out[2]["path"]
    shutil.copy(glb, f"{nom}.glb")
    print("OK", round(time.time() - t0), "s")
except Exception as e:
    print("ECHEC", type(e).__name__, str(e)[:500], round(time.time() - t0), "s")
