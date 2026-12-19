import shutil, sys, traceback
from gradio_client import Client, handle_file
try:
    c = Client("microsoft/TRELLIS.2", verbose=False)
    c.predict(api_name="/start_session")
    pre = c.predict(input=handle_file("leo_face.png"), api_name="/preprocess_image")
    path = pre["path"] if isinstance(pre, dict) else pre
    print("pretraite", path, flush=True)
    shutil.copy(path, "leo_face_detoure.png")
    out = c.predict(image=handle_file(path), seed=7, resolution="1024", decimation_target=80000, texture_size=2048, api_name="/generate_glb")
    print("sortie", out, flush=True)
    shutil.copy(out if isinstance(out, str) else out["path"], "leo_trellis.glb")
    print("OK")
except Exception:
    traceback.print_exc()
