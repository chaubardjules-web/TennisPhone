import shutil, sys, traceback
from gradio_client import Client, handle_file
try:
    c = Client("tencent/Hunyuan3D-2mv", verbose=False)
    out = c.predict(caption=None, image=None, mv_image_front=handle_file("leo_face.png"), mv_image_back=handle_file("leo_dos.png"),
        mv_image_left=None, mv_image_right=None, steps=30, guidance_scale=5.0, seed=1234, octree_resolution=384,
        check_box_rembg=True, num_chunks=8000, randomize_seed=False, api_name="/generation_all")
    print("sortie", out, flush=True)
    for i, f in enumerate(out[:2]):
        p = f["value"] if isinstance(f, dict) and "value" in f else (f["path"] if isinstance(f, dict) else f)
        shutil.copy(p, f"leo_hunyuan_{i}.glb")
    print("OK")
except Exception:
    traceback.print_exc()
