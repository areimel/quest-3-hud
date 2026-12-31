# Meta Touch Plus controller models

The headset app can show Meta's own Touch Plus controller models. Those files are **not part of
this repository** and are not covered by its MIT licence.

- **What:** two controller models, their animator controllers and two textures, copied unchanged
  from Meta XR Core SDK 210.0.0 (`com.meta.xr.sdk.core`).
- **Owner:** Copyright (c) Meta Platforms, Inc. and affiliates. All rights reserved.
- **Licence:** Oculus SDK License Agreement, <https://developers.meta.com/horizon/licenses/oculussdk/>.
  Read it before fetching the files. It allows the materials to be distributed as part of an
  application for Meta's devices; it does not allow them to be placed under open-source terms.
- **How they arrive:** `tools/fetch-meta-controllers.sh` downloads the SDK archive from Meta's
  package registry and copies the files, with Meta's `LICENSE.md` and `NOTICE.txt`, into
  `Assets/ThirdParty/MetaTouchPlus/`. Git ignores that folder.
- **Without them:** the app builds and runs with the generic controller model from Unity's template.

Do not commit anything from `Assets/ThirdParty/`, do not modify the files, and do not include them
in a build for hardware that is not Meta's.
