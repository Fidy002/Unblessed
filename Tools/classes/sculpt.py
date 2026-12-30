"""Makes a dense model out of every picture of a class. ComfyUI has to be running.

python_embeded/python.exe Tools/classes/sculpt.py C:/ComfyUI/klassen/habgier [only=head,hand] [seed=56] [fine=1024] [resolution=1536] [faces=400000]
"""
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import studio
home = sys.argv[1]; given = dict(a.split('=') for a in sys.argv[2:] if '=' in a); seed = int(given.get('seed', 56))
for file in sorted(os.listdir(home + '/bilder')):
    name = file[:-4]
    if not file.endswith('.png') or name.startswith('mask') or ('only' in given and name not in given['only'].split(',')): continue
    target = f'{home}/teile/{name}_{seed}.glb'
    if os.path.exists(target): print('there already:', target); continue
    studio.sculpt(f'{home}/bilder/{file}', target, seed, int(given.get('faces', 400000)), int(given.get('fine', 1024)), int(given.get('resolution', 1536)))
