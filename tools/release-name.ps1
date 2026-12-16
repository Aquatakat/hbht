# What a release is called (docs/systems/releases.md#the-releases-name), dot-sourced by package.ps1,
# release-notes.ps1 and the release workflow, so the name is written in one place.
#
# Releases are "beta N" while $ReleaseStage is 'beta'. To call them something else from the next release on, change it
# here before running the workflow: the packages' file names, the release's title on GitHub and the version the game
# shows on its title menu all follow. With no stage they're "vN". The number never changes with the name: it rises by one
# a release, and it's what an install compares to know a release is newer (the tag vN).
$ReleaseStage = 'beta'

# "beta 7", or "v7" with no stage.
function Get-ReleaseName([int]$Version) {
    if ($ReleaseStage) { "$ReleaseStage $Version" } else { "v$Version" }
}

# The packages' names start with this: "HBHT-beta-7", or "HBHT-v7".
function Get-ReleaseFileStem([int]$Version) {
    'HBHT-' + ((Get-ReleaseName $Version) -replace '\s+', '-')
}
