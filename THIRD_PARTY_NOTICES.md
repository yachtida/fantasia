# Third-party notices

The native background-overlay implementation in `Framework/WorldOverlayNode.cs` is derived in part from KamiToolKit's native addon, overlay-controller, node-linking, and texture-image-node design.

KamiToolKit: https://github.com/MidoriKami/KamiToolKit

MIT License

Copyright (c) 2024 MidoriKami

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.

---

The settings and tool windows are drawn with RebornMaterial, which is linked as a separate assembly (`RebornMaterial.dll`).

RebornMaterial: https://github.com/LTS-FFXIV/RebornMaterial

Copyright (c) The Combat Reborn Team

Licensed under the GNU Lesser General Public License, version 3 or any later version: https://www.gnu.org/licenses/lgpl-3.0.html

---

Fantasia versions through 0.10.0 included HIDSharp 2.1.0 by James F. Bellinger. Version 0.10.1 removes this library and all in-process HID discovery; the historic notice is retained.
License: see HIDSharp-LICENSE.txt. Input report mapping was independently checked
against the documented real-device captures at
https://github.com/MiguelSanzBr/8bitdo-ultimate2-linux/blob/main/docs/DINPUT_PROTOCOL.md.
The project does not modify controller firmware or configuration.
