namespace FindMyCat.Api.Contracts;

public sealed record HomeStationProvisioningResponse(
    string BrokerHost,
    int BrokerPort,
    string HomeStationTopic,
    string WifiScanTopic,
    string BrokerCaCertificate);
