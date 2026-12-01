Custom Scene Creator - tools
============================

You do not need any of these to use Custom Scene Creator. Building, navmesh editing and exporting all happen
inside the game. These are for three particular jobs.


check_scene_folders.py   (Python 3)
    Checks your scene folders for the three silent mistakes that make a scene load and look fine, but where
    nobody can walk or fight: a folder that shadows a stock scene, a folder whose name does not match the scene
    inside it, and a scene with no navmesh. Run it if people in your scene stand still.

        python check_scene_folders.py


bake_scene.py   (Python 3, with bake_config.json)
    Optional extra processing of an exported file, for work you want done the same way every time.
    Read README_BAKE.md first - you may not need it.


regenerate\   (PowerShell)
    Rebuilds the lists the editor's asset picker uses. Two reasons to run them:
      - the game has updated, and new props are missing from the picker;
      - you want YOUR OWN mod's prefabs in the picker.
    Read regenerate\README_REGENERATE.md first.

    Windows refuses unsigned PowerShell scripts, so run them like this:
        powershell -ExecutionPolicy Bypass -File <script>.ps1
    That applies to that one run only and changes nothing on your system.
