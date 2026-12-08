# VRC Tools

## Overview

VRC-Tools is a series of tools designed to optimize, enhance and make your life easy in Unity projects for your VRChat avatars.


## Features and usages

### Unused Bone Remover

This tool is designed to remove unused bones from GameObjects containing SkinnedMeshRenderer and VRCPhysBone components.
The script generates a clean copy of the GameObject with only the necessary bones.

1. Select a GameObject in your Scene or Hierarchy that you want to clean up.
2. Right-click on the GameObject in the Hierarchy tab and select `Pichu -> Unused Bone Remover`.
   - Alternatively, you can execute the script by navigating to `Tools -> Pichu -> Unused Bone Remover`.

### Parameters to MA parameters

The Parameters to MA Parameters script transforms a parameter file from VRChat into a Modular Avatar (MA) parameter script.

1. Add a new component to an object and select `Pichu -> Parameter to MA`.
2. Insert the parameter file into the designated input box.
3. Press `Create`.

**Note:** If an MA parameter script already exists on the object, you have the option to add new parameters to the existing script or clear the list and add the new ones.

### Bulk Upload

The Bulk Upload tool simplifies the process of uploading multiple VRChat avatars in one go.

You need to have the VRChat SDK window open and logged in for it to work.

Avatars that don't have blueprint attached will give an error.

1. Open the window navigating to `Window -> Pichu -> Bulk Upload`
2. Press `Upload All (X)`

Optionally, a small "always-on-top" window can show real-time upload progress (disabled by default).
If you prefer to use the popup, you can enable it here:
* Navigate to `Tools -> Pichu -> Options -> Bulk Upload Popup`

### Enforce Blendshape
The Enforce Blendshape tool ensures that a specified blendshape is consistently applied across the selected mesh, it will apply the blendshape to the mesh and remove it so no animation will change it.

1. Add the Enforce Blendshape component to your GameObject.
2. Select the mesh and the blendshapes that you want to have (Only the ones with >0 weight will show up)

### Path Deleter
The Path Deleter component allows you to remove relative paths from the avatar after building MA.

1. Add a new component to an object and select `Pichu -> Path Deleter`.
2. Type the relative path from the root of the avatar of the object you want to delete after building

### Component Remover (Play Mode Only)

This tool allows you to remove specific components or GameObjects from your avatar during Play Mode, while keeping them intact in Build Mode. It's ideal for cleaning up unnecessary components or testing without permanently removing anything.

1. Add a new component to an object and select `Pichu -> Component Remover Play Mode`.
2. Drag and drop the components or GameObjects you want to remove during Play Mode into the list.
3. When you enter Play Mode, the specified components or GameObjects will be automatically removed.
4. The components or GameObjects won't be deleted when building the avatar.

**Note:** The tool provides a warning if you attempt to add a `Transform` component to the list.

### Material replacer

This tool allows you to easily replace all the materials that are inside of a GameObject.
1. Right-click on a GameObject and select `Pichu -> Material replacer`
   - Alternatively, open the window via `Window -> Pichu -> Unused Bone Remover`.
2. Select the new material and choose which materials from the list you want to replace.

### Invert Texture

This tool allows you to easily invert one or multiple textures (black becomes white, white becomes black), which is especially useful for masks.

1. Right-click on one or more textures in the **Project window** and select `Pichu -> Invert Texture`
The tool will automatically create a new texture for each selected texture in the same folder, with `_inverted` appended to the filename.

### UnityPackage Auto Sorter

This tool automatically opens a window after importing a `.unitypackage`, allowing you to sort the imported assets into a chosen category while preserving their internal folder structure.
*(This tool disabled by default, Enable it by going to `Tools -> Pichu -> Enable Sort Imported Package`)*

1. Import a `.unitypackage` by double-clicking it or via `Assets -> Import Package -> Custom Package`.
2. After the import completes, the **Package Sorter** window will appear automatically.
3. Select a category (`Clothes`, `Models`, `Other`) for the imported assets.
4. Press **Sort**. Only the assets from the imported package will be moved, preserving folder structure.

### Material Property Finder

This tool lets you search and inspect all materials on a selected GameObject, including its children. 
You can filter by a specific property and view which materials have it.

1. Select a GameObject in your Scene or Hierarchy.
2. Open the tool via:
   - Right-click → `Pichu -> Material Property Finder`
   - Or `Tools -> Pichu -> Material Property Finder`
3. Enter the property name you want to search for.
4. Press **Search** to populate the list of materials.

### New Bone Parent From Selected

Creates a `Bone_Group` from the current bone selection and rebuilds the selected hierarchy as `Fake_*` bones tagged `EditorOnly`.
The goal is to centralize separated `VRCPhysBone` components into one parent without having to edit the FBX armature.

1. Select one or more bones in the Hierarchy.
2. Run:
   - `Tools -> Pichu -> New Bone Parent From Selected`
   - or right-click in Hierarchy -> `Pichu -> New Bone Parent From Selected`
3. Result:
   - One `Bone_Group` is created.
   - Selected roots are cloned under `Bone_Group` as `Fake_*`.
   - The first selected `VRCPhysBone` is copied to `Bone_Group`.
   - All `VRCPhysBone` components are removed from the selected bones.
   - A `ModularAvatarBoneProxy` is added/updated on selected bones (if Modular Avatar is installed).
  
### Batch Package Importer

This tool allows you to import multiple `.unitypackage` files and ZIP archives at once.

1. Open the window navigating to `Window -> Pichu -> Batch Package Importer`.
2. **Add Files:**
   - Drag and drop `.unitypackage` or `.zip` files into the **FILE DROP AREA**.
   - Or press the **Browse Files...** button to select them manually.
3. **ZIP Handling:** 
   - If a ZIP file is added, the tool automatically scans it for internal packages. 
   - Use the foldout arrow to see the `.unitypackage` files inside and use the checkboxes to select only the ones you want to import.

### UV Mesh Inspector

This tool lets you visually match parts of a mesh to their corresponding area on a texture, useful for figuring out which UV island belongs to which part (e.g. a hair strand).

1. Open the window via `Tools -> Pichu -> UV Mesh Inspector` (or right-click a GameObject).
2. Drag a `SkinnedMeshRenderer`/`MeshRenderer` (or its GameObject) into **Target Renderer** and pick a **Material Slot**.
3. Press **Pick In Scene**, then click on the mesh in the Scene view — or click directly on the texture preview — to mark the matching point and highlight its UV island.
4. Use the scroll wheel to zoom, and right-click or middle-click drag to pan the preview.
5. Press **Save UV as...** to export the current UV layout as a PNG.

### UV Editor

A Blender-style UV editor: pick a mesh/material, edit its UVs directly on the texture with real-time feedback on the actual mesh, then save the result as a brand new mesh asset without ever touching the original.

1. Open the window via `Tools -> Pichu -> UV Editor` (or right-click a `SkinnedMeshRenderer`/`MeshRenderer` and choose **Open UV Editor**).
2. Drag a renderer into **Target Renderer** and pick a **Material Slot**.
3. Click a point to select and drag it, Shift+click to add/remove, drag empty space to box-select, or press `L` to select the whole UV island under the cursor.
4. With a selection, press `G` (move), `S` (scale) or `R` (rotate) — move the mouse to preview live, click/Enter to confirm, Esc to cancel. `X`/`Y` locks Move/Scale to that axis, and pressing another of G/S/R mid-transform switches to it directly.
5. Scroll to zoom, right-click or middle-click drag to pan.
6. While the window is open, the renderer's mesh is swapped for a live preview copy so edits show up in real time on the mesh itself (Scene view included); the original is restored automatically when you switch renderers or close the window.
7. **Reset Selection** reverts only the selected points back to their original UVs. **Save Mesh As...** saves the edited layout into a new mesh asset, leaving the original mesh untouched.
8. **Pick Point** drops a red marker on the mesh and texture instead of editing (same picker as UV Mesh Inspector) — toggle it off to go back to editing points.

### Bone Tools (Bone Picker + Mirror)

This tool overlays a skinned mesh's bones as clickable "sticks" in the Scene view, letting you select and inspect the rig without hunting through the Hierarchy, plus an optional mirror mode for editing symmetric bones together.

*(Disabled by default, enable it via `Tools -> Pichu -> Options -> Bone Tools`)*

1. Select a `SkinnedMeshRenderer` (or GameObject with one).
2. Enable the overlay via `Tools -> Pichu -> Bone Tools -> Bone Picker`, or the "Bone Picker" toggle in the **Pichu Tools** panel docked in the Scene view.
3. Click a bone stick to select it in the Hierarchy — Move/Rotate/Scale gizmos keep working normally alongside it.
4. Only bones weighted to the mesh (plus their parent chain and chain-end tips) are shown; unweighted parent bones are grayed out.
5. Enable `Tools -> Pichu -> Bone Tools -> Mirror Bone` to automatically apply the same rotation/position/scale change to the opposite-side bone (matched by `_L`/`_R`, `.L`/`.R`, `Left`/`Right`, etc. in the name), mirrored across the avatar root's left/right axis.

## Installation
1. **VCC Listing**
   - Go to [My VRChat Creator Companion listing](https://raspichu.github.io/vpm-listing/)
   - Press "Add to VCC"
   - Go to your project in `VCC -> Manage Project`
   - Search and add `Pichu VRC tools`
     
2. **Manual Installation:**
   - Clone or download this repository.
   - Add the files to your project.

3. **Unity Package:**
   - Alternatively, download the `dev.raspichu.vrc-tools.unitypackage` file from the [releases](https://github.com/raspichu/VRC-Tools/releases) section.
   - Import the package into your Unity project by double-clicking it or using `Assets -> Import Package -> Custom Package`.

## License

This project is licensed under the MIT License

## Author

- [Pichu](https://github.com/raspichu)
