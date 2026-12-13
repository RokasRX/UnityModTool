# UnityModTool

Projektų architektūros dokumentas: [III užduoties architektūros dokumentas](III-uzduoties-architekturos-dokumento-sablonas.md).

UnityModTool is a desktop application for viewing and editing data in Unity asset files. It can show component properties, preview supported meshes and textures, and import or export component and model data.

The program is intended for working with local Unity asset files.

## Download and launch

You do not need to install .NET to run a release download. Release packages are self-contained and include the files needed to run the program.

1. Open the [Releases page](https://github.com/RokasRX/UnityModTool/releases).
2. Download the ZIP file for your operating system:
   - Windows 64-bit: `UnityModTool-windows-x64.zip`
   - Linux 64-bit: `UnityModTool-linux-x64.zip`
   - macOS Intel: `UnityModTool-macos-x64.zip`
   - macOS Apple silicon: `UnityModTool-macos-arm64.zip`
3. Extract the ZIP file. Run the program from the extracted folder.

### Windows

Open the extracted folder and double-click `UnityModTool.exe`. If Windows asks whether to allow the program to run, review the prompt and choose whether to continue.

### Linux

Open the extracted folder and run `UnityModTool`. If your file manager does not offer a way to run it, open a terminal in that folder and enter:

```sh
chmod +x ./UnityModTool
./UnityModTool
```

### macOS

The program is unsigned, so macOS may prevent it from opening after extraction. Before launching it, open Terminal and run the following command, replacing the example path with the actual path to the extracted program:

```sh
xattr -d com.apple.quarantine /path/to/extracted/UnityModTool
```

Then open `UnityModTool` from the extracted folder. Choose the package that matches your Mac: `macos-arm64` for Apple silicon or `macos-x64` for Intel.

## Build and run from source

To build the program yourself, install the **.NET 10 SDK** for your operating system from [Microsoft's .NET download page](https://dotnet.microsoft.com/download/dotnet/10.0). The SDK includes the tools needed to compile and run the program.

Get the source code by downloading the repository ZIP from the [GitHub project page](https://github.com/RokasRX/UnityModTool) and extracting it, or by cloning the repository:

```sh
git clone https://github.com/RokasRX/UnityModTool.git
```

Open a terminal in the extracted or cloned `UnityModTool` project folder. On the first run, .NET may take a little while to download the project dependencies.

### Windows

In PowerShell, from the project folder, run:

```powershell
dotnet run --project .\UnityModTool\UnityModTool.csproj
```

### macOS and Linux

In Terminal, from the project folder, run:

```sh
dotnet run --project ./UnityModTool/UnityModTool.csproj
```

These commands compile the source and launch the application. If the build succeeds but the program does not start, check that the .NET 10 SDK is installed and that the terminal is open in the folder containing the `UnityModTool` directory.

## Run the tests

The test suite checks parts of the program such as asset data conversion, component editing, and file handling. You need the **.NET 10 SDK** installed. You do not need to launch the application or install Unity to run the tests.

Open PowerShell on Windows or Terminal on macOS and Linux, then change to the repository's root folder. This is the folder containing the `README.md`, `UnityModTool`, and `UnityModTool.Tests` entries. Run:

```sh
dotnet test ./UnityModTool.Tests/UnityModTool.Tests.csproj  
```

The first run may take longer because .NET restores the test and application dependencies. When the command finishes, it reports whether the tests passed or failed.

## Using the program

The main window contains several panels:

- **Open Files** lists asset files that you have opened.
- **Scene Hierarchy** lists the components or assets in the selected file. Each entry shows its type and Path ID.
- **Properties** shows the selected component's data. Editable values and arrays can be changed here.
- **Visual Preview** displays supported Unity Mesh and Texture2D assets, and is also used for model import.
- **JSON Preview** displays the selected component as JSON and lets you apply JSON data.

### Open a Unity asset file

1. Find the Unity asset file you want to inspect. Make a backup before editing it.
2. Drag the file into the **Open Files** panel. You can also drag in a folder. The program searches that folder and its subfolders for files it can open.
3. Select the file in **Open Files**.
4. Select an entry in **Scene Hierarchy** to view its properties and, when supported, its visual or JSON preview.

The program only opens files it recognizes as Unity asset files. A file that cannot be read will not be added to the list.

### Edit component properties

Select a component in **Scene Hierarchy**. In **Properties**, edit the displayed text, number, or checkbox values. Arrays have controls to add or remove elements. Changes are applied to the open file in memory. They are not written to disk until you save the file.

Changed components are marked with an asterisk (`*`) in **Scene Hierarchy**. To save, right-click the opened file in **Open Files** to open its context menu, then choose:

- **Save** to replace the currently opened file.
- **Save As...** to write the changes to another file.

Saving changes the asset file itself. Keep an untouched backup if you may need to restore the original.

### Export or import raw component bytes

To export the selected component's raw bytes:

1. Right-click the component in **Scene Hierarchy** to open its context menu.
2. Choose **Export bytes...** and select where to save the `.dat` file.

To replace a component with raw bytes:

1. Select the target component in **Scene Hierarchy**.
2. Drag one bytes file onto that component.
3. Save the asset file when you are ready to write the changes to disk.

You can also replace a byte-data property (shown as `TypelessData`) by dragging one file onto its byte preview in **Properties**.

### Export or import component data as JSON

Select a component to display its JSON in **JSON Preview**. To export or copy the JSON, click in the text area, select the text, and copy it. You can paste it into a text editor or another application to save it as a `.json` file.

To import JSON from a file, drag one `.json` file onto the **JSON Preview** panel. The JSON is loaded into the editor. Choose one of these options:

- Leave **Auto-apply** unchecked, review the JSON, and click **Apply JSON** when ready.
- Check **Auto-apply** to apply valid JSON edits automatically when you leave the editor.

Changes are made in memory. Save the asset file through **Open Files** to write them to disk.

### Preview and export meshes

Select a Unity `Mesh` entry in **Scene Hierarchy** to show it in **Visual Preview**. You can rotate and zoom the 3D view using the mouse.

To export the displayed mesh, right-click in **Visual Preview** to open its context menu, then choose one of the listed formats. Available formats include OBJ, FBX, and glTF where supported by the program.

To import a model:

1. Select the Unity `Mesh` entry that should receive the model.
2. Drag one supported model file into **Visual Preview**.
3. Review the status message, then save the asset file through **Open Files**.

Importing a model replaces mesh data in the selected Unity Mesh. In some cases, triangle position data also replaces baked collision data. The game may then require collision data to be rebuilt or cooked. Keep a backup of the original asset file.

### Preview and export textures

Select a Unity `Texture2D` entry to display it in **Visual Preview**. To save the displayed texture, right-click in the preview to open its context menu, then choose **Export as PNG**.

## Notes

- Not every component has an editable property layout or a visual preview.
- The program can edit asset data, but it does not check whether a game accepts a particular change.
- Importing or changing asset data can make a file unusable. Work on copies whenever possible.
