# Interim Checkpoint — Asset Dependencies

## Scope

V1 through R10 Batch B2b-1.

This checkpoint preserves project implementation and research progress. Neither V1 nor R10 is formally complete.

## External Dependencies

| Dependency | Requirement |
|---|---|
| Unity | 6000.6.11f1 |
| UniVRM | 0.131.4 |
| VRoid characters | Director-authored male and female models |
| Environment assets | Existing locally imported environment packages |
| Animation assets | Existing ThirdParty animation packages |
| Local inference runtime | llama.cpp |
| Local reasoning model | Qwen3-4B Q4_K_M GGUF |

## Repository Exclusions

Assets with restricted or unverified redistribution rights must remain outside the remote repository.

Exclude credentials, local inference binaries and models, generated caches, unnecessary archives, machine-specific configuration, and sensitive raw research logs.

## Restoration Requirements

- Restore excluded assets to their original project paths.
- Preserve corresponding Unity metadata and GUID references.
- Preserve third-party license notices.
- Restore compatible UniVRM dependencies at the recorded version.
- Configure the local inference endpoint and authentication outside version control.

## Verification Status

Existing local project verification:

- EditMode: 118/118 passed.
- PlayMode: 24/24 passed.
- Console: 0 errors and 0 warnings.
- Legacy trace: 3,852 matching checkpoints, as recorded in the implementation handoff.

Clean-clone restoration and full dependency reproducibility have not been verified.

Exact excluded asset paths and package restoration procedures must be consolidated in a future repository reproducibility review.