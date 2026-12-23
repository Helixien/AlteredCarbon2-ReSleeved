# RimWorld 1.7 mod development

* When you are unsure what the user means, ask for clarification and wait for their answer before acting on the unclear part.
* Never generate new artwork unless the user explicitly asks you to create it.
* Before writing or changing custom code for any feature, check whether Vanilla Expanded Framework (VEF) already provides the required behaviour for RimWorld 1.7. Prefer its existing features and XML configuration when they meet the requirements.
* Always ask for the user's approval before writing or changing custom code. Explain what vanilla RimWorld and VEF cannot do and what code you propose. Wait for explicit approval, then implement only the approved behaviour.
* Keep infrastructure-only work internal. Make player-facing features fully usable through the mod's normal controls. Never add a read-only preview, hidden test mode, Dev Mode requirement, or special key combination to access a feature unless the user explicitly requests it. If the requested behaviour cannot be delivered as agreed, explain the limitation and ask before substituting a partial implementation.
* All XML files must follow vanilla RimWorld 1.7's folder structure. Check where the game places equivalent XML files and mirror that layout in the mod.
* The original author Oskar Potocki has given permission for the local only mod and this has been verified.

## Optional Mod Compatibility

All third-party mod compatibility must remain strictly optional, isolated,
and consistent with the existing architecture of the project.

### Compatibility Audits

- Limit compatibility audits to static code review.
- If a specific question requires in-game verification, explain what remains uncertain and why starting RimWorld is necessary. Ask the player for express permission and wait for approval before launching the game, including headless runs or isolated test copies.
- Without approval, report the findings from the static review and identify any unverified behaviour.

### Architectural Requirements

- Examine existing compatibility implementations before introducing new ones.
- Follow established project conventions and reuse existing compatibility infrastructure.
- Keep mod-specific logic inside dedicated compatibility classes and directories.
- Core functionality must remain independent of individual third-party mods.
- Never replace an existing core function or operation with a mod-specific wrapper.
- Never name core functions, fields, variables, or general-purpose infrastructure after a third-party mod.
- Never route normal core execution through a third-party mod's compatibility class.
- Never introduce a mandatory dependency on an optional mod.

### Changes to Core Code

- Keep changes outside dedicated compatibility files to an absolute minimum.
- Prefer existing extension points, compatibility entries, conditional hooks, and conditionally installed Harmony patches.
- Preserve the original execution flow, responsibilities, and behaviour of core functions.
- Mod-specific operations must be guarded by an appropriate compatibility check.
- Any genuinely reusable functionality must have a neutral name and a clear purpose independent of the third-party mod.
- Do not disguise mod-specific functionality behind generic names to circumvent these requirements.

### Behaviour Without the Optional Mod

- Users without the optional mod must retain the original gameplay behaviour.
- Avoid unnecessary runtime overhead, memory allocations, reflection, patches, and additional save data when the optional mod is absent.
- Exceptions required for save migration or safe mod removal must be narrowly scoped and explicitly approved.

### Mandatory Approval

Obtain explicit user approval before:

- Introducing a new compatibility architecture.
- Replacing or restructuring existing core functionality for compatibility purposes.
- Introducing persistent mod-specific state into core classes.
- Changing behaviour for users without the optional mod.
- Departing from established compatibility conventions.

Explain the proposed change, why existing infrastructure is insufficient,
which core files would be affected, and what alternatives are available.

Approval to implement compatibility does not constitute approval to
change the project's core architecture.

### Verification

Before declaring compatibility complete:

- Review the complete diff against the original implementation.
- Identify and justify every change outside dedicated compatibility files.
- Verify functionality with the optional mod enabled and disabled.
- Verify that existing functionality remains unaffected.
- Verify that no mandatory assembly or package dependency has been introduced.
- Report any remaining limitations, architectural deviations, and untested behaviour.

Successful compilation and functional tests alone are insufficient to
establish architectural compliance.

## Architectural Integrity

Respect the existing architecture, coding conventions, and separation of
responsibilities throughout the project.

Do not independently introduce architectural changes, broad refactors,
new abstraction layers, or changes in ownership of existing functionality
when implementing a requested feature.

If the requested functionality genuinely requires architectural changes,
present the proposed design and obtain explicit approval before proceeding.

Always distinguish between permission to implement a feature and
permission to redesign the systems that feature interacts with.

Minimize the scope of changes. Preserve unrelated code and functionality.
Do not add comments to source code unless explicitly requested.
