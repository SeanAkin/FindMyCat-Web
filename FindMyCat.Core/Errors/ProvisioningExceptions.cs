using System.Net;

namespace FindMyCat.Core.Errors;

public sealed class ProvisioningNotConfiguredException(string missing)
    : FindMyCatException(HttpStatusCode.Conflict, ErrorCodes.ProvisioningNotConfigured,
        "The server is missing configuration that the devices need to connect. Run ./findmycat.py start to setup.",
        logDetail: missing);