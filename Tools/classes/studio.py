"""What the classes need from the local ComfyUI (run_nvidia_gpu.bat has to be running): a picture painted over in places, and a picture turned into a model.

Used by sculpt.py. Waits as long as a game of Fidy's is running: both want the graphics card.
"""
import json, os, shutil, subprocess, sys, time, urllib.error, urllib.request

SERVER, COMFY = 'http://127.0.0.1:8188', 'C:/ComfyUI/ComfyUI_windows_portable/ComfyUI'
HERE = os.path.dirname(os.path.abspath(__file__))


def ask(path, body=None):
    request = urllib.request.Request(SERVER + path, json.dumps(body).encode() if body is not None else None, {'Content-Type': 'application/json'})
    try: return json.load(urllib.request.urlopen(request, timeout=30))
    except urllib.error.HTTPError as e: sys.exit('ComfyUI refuses: ' + e.read().decode()[:3000])


def played():
    """Short trials of other copies do not count."""
    ask_windows = "Get-CimInstance Win32_Process -Filter \"name like 'Godot%'\" | % CommandLine"
    lines = subprocess.run(['powershell', '-NoProfile', '-c', ask_windows], capture_output=True, text=True, errors='ignore').stdout.splitlines()
    return any('--trial' not in l and '--headless' not in l for l in lines if 'odot' in l)


def run(flow, target, ending):
    """Sends it off, waits, and puts what came out where it belongs."""
    while played(): print('a game is running, waiting', flush=True); time.sleep(60)
    start, job = time.time(), ask('/prompt', {'prompt': flow})['prompt_id']
    while not (done := ask('/history/' + job)): time.sleep(1)
    done = done[job]
    saved = [f for o in done['outputs'].values() for kind in o.values() if isinstance(kind, list) for f in kind if isinstance(f, dict) and f.get('filename', '').endswith(ending)]
    if not saved: sys.exit('FAILED ' + target + json.dumps(done['status'])[-2500:])
    os.makedirs(os.path.dirname(target), exist_ok=True)
    shutil.copy2(os.path.join(COMFY, 'output', saved[0]['subfolder'], saved[0]['filename']), target)
    print('done', target, round(time.time() - start), 's', flush=True)


def lend(picture):
    """ComfyUI only reads its own folder."""
    name = 'klasse_' + os.path.basename(os.path.dirname(picture)) + '_' + os.path.basename(picture)
    shutil.copy2(picture, f'{COMFY}/input/{name}')
    return name


def node(kind, **inputs): return {'class_type': kind, 'inputs': inputs}


def repaint(picture, mask, text, target, seed=1, denoise=1.0, steps=9):
    """Paints over the white places of the mask and leaves the rest. Without a mask: all of it. Sides have to be multiples of 16."""
    flow = {
        '1': node('LoadImage', image=lend(picture)),
        '5': node('UNETLoader', unet_name='z_image_turbo_int8_convrot.safetensors', weight_dtype='default'), '6': node('ModelSamplingAuraFlow', model=['5', 0], shift=3.0),
        '7': node('CLIPLoader', clip_name='qwen_3_4b_fp8_mixed.safetensors', type='lumina2'), '8': node('VAELoader', vae_name='ae.safetensors'),
        '9': node('CLIPTextEncode', clip=['7', 0], text=text), '10': node('ConditioningZeroOut', conditioning=['9', 0]),
        '11': node('VAEEncode', pixels=['1', 0], vae=['8', 0]),
        '13': node('KSampler', model=['6', 0], seed=seed, steps=steps, cfg=1.0, sampler_name='euler', scheduler='simple', positive=['9', 0], negative=['10', 0], latent_image=['11', 0], denoise=denoise),
        '14': node('VAEDecode', samples=['13', 0], vae=['8', 0]), '16': node('SaveImage', images=['14', 0], filename_prefix='klassen/bild')}
    if mask:
        flow['2'] = node('LoadImageMask', image=lend(mask), channel='red')
        flow['12'] = node('SetLatentNoiseMask', samples=['11', 0], mask=['2', 0])
        flow['13']['inputs']['latent_image'] = ['12', 0]
    run(flow, target, '.png')


def sculpt(picture, target, seed=56, faces=300000, fine=1024, target_resolution=1024, texture=4096, shape_seed=42):
    """A dense model of the picture. fine: cells of the skin laid over it."""
    with open(HERE + '/pixal3d_workflow.json') as f: flow = json.load(f)
    flow['1']['inputs']['image'] = lend(picture)
    flow['17']['inputs']['seed'] = seed
    flow['22']['inputs']['seed'] = flow['24']['inputs']['seed'] = shape_seed
    flow['23']['inputs']['target_resolution'] = target_resolution
    flow['29']['inputs']['resolution'] = fine
    flow['30']['inputs']['target_face_count'] = faces
    flow['32']['inputs']['resolution'] = flow['33']['inputs']['texture_size'] = texture
    # The finest things are taken from the dense model later on, in Blender.
    for n in ('34', '35'): del flow[n]
    for n in ('occlusion', 'normal_map'): del flow['36']['inputs'][n]
    flow['37']['inputs']['filename_prefix'] = '3d/klassen'
    run(flow, target, '.glb')
