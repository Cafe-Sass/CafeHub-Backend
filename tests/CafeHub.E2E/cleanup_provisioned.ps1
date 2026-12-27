# Drops ONLY the test tenant of flow 23, on LOCAL B. Exact names, never a pattern. Never asks for a password.
$psql = 'C:\Program Files\PostgreSQL\18\bin\psql.exe'
$env:PGPASSFILE = 'C:\cafehub_local_B\config\pgpass.conf'
$db = 'cafehub_tenant_zz_prov_test'
$roles = @("${db}_app", "${db}_owner")

function Ask([string]$sql) {
  $result = & $psql -h 127.0.0.1 -p 55433 -U postgres -d postgres -w -At -v ON_ERROR_STOP=1 -c $sql
  if ($LASTEXITCODE -ne 0) { throw 'cleanup: psql failed, nothing can be assumed' }
  return $result
}

if (Ask "SELECT 1 FROM pg_database WHERE datname = '$db'") { Ask "DROP DATABASE $db WITH (FORCE)" | Out-Null; Write-Host "cleanup dropped database $db" }
foreach ($role in $roles) {
  if (Ask "SELECT 1 FROM pg_roles WHERE rolname = '$role'") { Ask "DROP ROLE $role" | Out-Null; Write-Host "cleanup dropped role $role" }
}
