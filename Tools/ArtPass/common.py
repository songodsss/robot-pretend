import os
REPO = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "../.."))
PACKS = os.path.join(REPO, "Assets/RobotPretend/Art/Packs")
QTEX = os.path.join(PACKS, "Quaternius_SciFi/Textures") + "/"
KCOLOR = os.path.join(PACKS, "Kenney_Factory/Textures/colormap_robotpretend.png")
def fbx_path(mid):
    pack, rest = mid.split('/', 1)
    return os.path.join(PACKS, "Quaternius_SciFi" if pack == 'Q' else "Kenney_Factory", rest + ".fbx")
