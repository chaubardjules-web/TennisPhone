import shutil, sys, traceback
from gradio_client import Client, handle_file
space = sys.argv[1]
try:
    c = Client(space, verbose=False)
    args = dict(image=None, mv_image_front=handle_file("leo_face.png"), mv_image_back=handle_file("leo_dos.png"),
        mv_image_left=None, mv_image_right=None, steps=30, guidance_scale=5.0, seed=1234, octree_resolution=384,
        check_box_rembg=True, num_chunks=8000, randomize_seed=False, api_name="/shape_generation")
    if "2.1" not in space:
        args["caption"] = None
    out = c.predict(**args)
    print("sortie", out, flush=True)
    f = out[0]
    p = f["value"] if isinstance(f, dict) and "value" in f else (f["path"] if isinstance(f, dict) else f)
    shutil.copy(p, "leo_forme.glb")
    print("OK", p)
except Exception as e:
    print("ERREUR", str(e)[:400])
