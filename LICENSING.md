# Licensing

Copeland, Machina.UI and Aurelian are licensed under the GNU General Public License,
version 3 ([LICENSE](LICENSE)). A package whose metadata says `GPL-3.0-or-later` also allows
later versions. Programs you compile with Copeland are yours, under the exception below.

## Copeland output exception

This is an additional permission under section 7 of the GNU General Public License,
version 3.

> "Copeland" is the compiler and tools in `src/Copeland`, and the Visual TypeScript shader
> compiler in `src/Aurelian/Aurelian.Shaders`, not counting the shaders in its `Assets`
> folder. "Output" is what Copeland produces from your source: for example C#, JavaScript, HLSL, SPIR-V, WGSL, assemblies and web
> bundles. "Runtime Material" is any part of Copeland that its tools copy into, generate in
> or link with Output so that it runs. It includes emitted helper functions and types, the
> worker and browser host scripts, and `Copeland.TS.Sidecar`. It also includes the starter
> templates.
>
> The copyright holders of Copeland permit you to use, copy, modify and convey Output, and
> Runtime Material as part of Output or of a project made from a starter template, under
> terms of your choice.

In practice, an application compiled with Copeland can be closed source, and needs no
Copeland notice.

The exception does not cover:

- the compiler and tools themselves, or a product that offers Copeland's compiler as part of
  its own function;
- your source, and libraries you compile or link, which keep their own licences. This
  includes Machina.UI, Aurelian and its built-in shader library, which stay under GPLv3 when
  they are compiled into a program.

If you modify Copeland, you may keep this exception for your version, or remove it.

## Other parts

- The temporal anti-aliasing policy in Aurelian's shader library is adapted from Three
  Telos under the MIT License.
- Third-party components: [src/Copeland/THIRD_PARTY_NOTICES.md](src/Copeland/THIRD_PARTY_NOTICES.md)
  and the notices beside the code they apply to.
