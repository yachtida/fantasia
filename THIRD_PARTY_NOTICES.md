# Third-party notices

Fantasia 0.12.0+ is a standalone Dalamud plugin. Static encounter metadata and selected read-only encounter rules are derived from the BSD-3-Clause BossMod/Boss Mod Reborn source by Andrew Gilewsky and contributors; see LICENSE and source attribution in BossMod/Modules. The historical BMR source is retained solely as reference for the offline generator. No BMR, RebornMaterial or HIDSharp runtime code is distributed in Fantasia 0.12.0+. Fantasia 0.12.7 reintroduces KamiToolKit only for its opt-in native quest window.

Quest and map-marker data is read from the installed game's client data through Lumina, and map marker / quest schema checks were compared with the public xivapi/ffxiv-datamining CSV exports. Game data and FFXIV remain the property of their respective owners.

vnavmesh and Questionable are optional IPC integrations; their source or binaries are not distributed in this plugin.

## DotRecast (optional ground pathfinding patch)

Fantasia 0.12.5 includes an altered DotRecast.Detour.dll as an optional embedded payload; it is NOT loaded by Fantasia. The user may explicitly opt in to replacing the compatible, separately installed vnavmesh dependency after game exit. Modified source: https://github.com/yachtida/DotRecast/tree/ee11bce0ae55636e2cdc64acbf8fd1a62c677a9d. The indexed heap and debug logging guard are modifications; vnavmesh itself is not redistributed.

Copyright (c) 2015 Mikko Mononen memon@inside.org, Piotr Piastucki, choi ikpil ikpil@naver.com


This software is provided 'as-is', without any express or implied
warranty.  In no event will the authors be held liable for any damages
arising from the use of this software.

Permission is granted to anyone to use this software for any purpose,
including commercial applications, and to alter it and redistribute it
freely, subject to the following restrictions:

1. The origin of this software must not be misrepresented; you must not
claim that you wrote the original software. If you use this software
in a product, an acknowledgment in the product documentation would be
appreciated but is not required.
2. Altered source versions must be plainly marked as such, and must not be
misrepresented as being the original software.
3. This notice may not be removed or altered from any source distribution.


## KamiToolKit (optional native quest window)

Pinned MIT-licensed API 15 source revision https://github.com/MidoriKami/KamiToolKit/tree/a1a5e654c1d2f89704f4621c1d1683f1cba059a0 (before the upstream license change). The exact unmodified source is compiled in CI. No existing game addon is edited by Fantasia's new window.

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

## Historical cactbot support (0.12.39–0.12.41 only; no longer distributed)
 
The former optional importer read a source archive directly downloaded by the user from https://github.com/OverlayPlugin/cactbot (Apache-2.0). The archive is kept unmodified, including its upstream LICENSE and attribution, in the player's configuration directory. Fantasia 0.12.39 also offered an optional, separately downloaded, reproducibly built cactbot Raidboss JavaScript archive from https://github.com/OverlayPlugin/cactbot/tree/3b179f895b994fdd7c40fb3643b0b7dd1778b68d. The Apache-2.0 LICENSE is included with that archive. The headless adapter is Fantasia code; upstream trigger and timeline sources are not rewritten. Those older releases shipped Jint (BSD-2-Clause) and Acornima (BSD-3-Clause); no ACT, browser engine, Node runtime or Electron is distributed. The optional archive includes the JSON5 and esbuild licenses. Static imported Japanese messages are attributed to cactbot.

## Historical notices (versions before 0.12.0)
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


## Historical dependency: Jint 4.19.0 (not distributed in the BMR IPC wrapper)

BSD 2-Clause License

Copyright (c) 2013, Sebastien Ros
All rights reserved.

Redistribution and use in source and binary forms, with or without modification, are permitted provided that the following conditions are met:

1. Redistributions of source code must retain the above copyright notice, this list of conditions and the following disclaimer.

2. Redistributions in binary form must reproduce the above copyright notice, this list of conditions and the following disclaimer in the documentation and/or other materials provided with the distribution.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
## Historical dependency: Acornima 1.9.3 (not distributed in the BMR IPC wrapper)

Copyright (c) Adam Simon. All rights reserved.
BSD 3-Clause License - https://opensource.org/licenses/BSD-3-Clause

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are met:

* Redistributions of source code must retain the above copyright notice, this
  list of conditions and the following disclaimer.

* Redistributions in binary form must reproduce the above copyright notice,
  this list of conditions and the following disclaimer in the documentation
  and/or other materials provided with the distribution.

* Neither the name of Acornima nor the names of its
  contributors may be used to endorse or promote products derived from
  this software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS"
AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE
IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE
FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL
DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR
SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER
CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY,
OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
