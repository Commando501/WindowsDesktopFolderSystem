[CmdletBinding()]
param(
    [AllowEmptyString()]
    [string] $Setting
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

switch ($Setting.Trim().ToLowerInvariant()) {
    'true' { 'Required'; break }
    'false' { 'Disabled'; break }
    default { throw 'RELEASE_SIGNING_REQUIRED must be explicitly true or false.' }
}
