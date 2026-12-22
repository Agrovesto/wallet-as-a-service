using Agrovesto.Backend.API.Hosting;

if (DatabaseMigrationRunner.TryGetDatabaseMigrationArguments(args, out var applicationArgs))
{
    await DatabaseMigrationRunner.ApplyPendingMigrationsAsync(applicationArgs, "wallet");
    return;
}

var app = NomaosMicroserviceHost.Build(args, "wallet", [
    "Agrovesto.Backend.API.Controllers.V2.BankController",
    "Agrovesto.Backend.API.Controllers.V2.Internal.UserWalletController"
]);
app.Run();
