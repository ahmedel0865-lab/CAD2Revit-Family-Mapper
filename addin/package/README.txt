DMC Remapper - standalone Revit add-in (no pyRevit needed)
=====================================================================

INSTALL
  1. Close Revit.
  2. Unzip this folder anywhere (e.g. Downloads).
  3. Double-click Install.bat.
     It installs DMC Remapper for every Revit 2022 / 2023 / 2024 / 2025 / 2026 found
     on this PC, for your Windows user only (no administrator rights needed).
  4. Start Revit. When Revit asks about loading an unsigned add-in
     ("DMC Remapper"), click "Always Load".
  5. A new "DMC Remapper" tab appears with "Place Families".

  Manual install (if Install.bat is blocked by IT policy):
    Copy  <version>\DMCRemapper.addin  and the folder  <version>\DMCRemapper
    into  %AppData%\Autodesk\Revit\Addins\<version>\
    then right-click DMCRemapper\DMCRemapper.dll > Properties > tick "Unblock".

AUTOMATIC UPDATES
  After this install, DMC Remapper updates itself: Revit checks for a new version in the
  background, and it is installed when you close the last Revit window. The next start
  shows what's new. Tools > About shows the status and has "Check for updates".
  Settings: %AppData%\DMCRemapper\update.ini (AutoUpdate = false turns it off;
  Source = github, or a shared folder such as \\server\share\DMCRemapper).
  Log: %AppData%\DMCRemapper\updates\update.log

UNINSTALL
  Double-click Uninstall.bat (close Revit first).

USE
  1. Load your families (face-based for ceiling/wall devices) and link the DWG
     in the floor plan of the target level.
  2. DMC Remapper > Place Families. The window opens on a DWG already.
  3. Step 1: check the DWG, the Level and the Host default.
     Step 2: pick the Revit family for each CAD block (type in the box to
     search, or click Auto-match families), set Elevation (mm) and Host.
     (Skip) = do not place.
  4. Step 3: Preview (nothing is changed; closing the summary returns to
     the grid), then Place families. One Ctrl+Z undoes the whole run.
  5. The grid is remembered per project. Open/Save mapping reads and writes
     xlsx/csv files (example: templates\mapping_template.xlsx).
  6. Logs: Documents\DMCRemapper\Logs\<project>\

SETTINGS
  %AppData%\DMCRemapper\settings.ini  (created on first run; open in Notepad)

Full guide: https://github.com/ahmedel0865-lab/SmartHost-MEP
