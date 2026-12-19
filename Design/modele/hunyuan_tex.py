import shutil, sys
from gradio_client import Client, handle_file
space, tag, mode = sys.argv[1], sys.argv[2], sys.argv[3]
try:
    c = Client(space, verbose=False)
    args = dict(steps=30, guidance_scale=5.0, seed=1234, octree_resolution=384, check_box_rembg=True, num_chunks=8000,
                randomize_seed=False, api_name="/generation_all")
    if mode == 'mv':
        args.update(image=None, mv_image_front=handle_file("leo_face.png"), mv_image_back=handle_file("leo_dos.png"), mv_image_left=None, mv_image_right=None)
    else:
        args.update(image=handle_file("leo_face.png"), mv_image_front=None, mv_image_back=None, mv_image_left=None, mv_image_right=None)
    if "2.1" not in space:
        args["caption"] = None
    out = c.predict(**args)
    print("sortie", str(out)[:600], flush=True)
    for i, f in enumerate(out[:2]):
        p = f["value"] if isinstance(f, dict) and "value" in f else (f["path"] if isinstance(f, dict) else f)
        shutil.copy(p, f"leo_{tag}_{i}.glb")
        print("copie", p)
    print("OK")
except Exception as e:
    print("ERREUR", str(e)[:500])
