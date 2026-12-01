namespace SaigonBite.Web.Data;

public record DeliveryLocation(string Key, string Address, double Latitude, double Longitude);

/// <summary>
/// Sample delivery addresses with coordinates. Distance is the straight-line (Haversine) distance from the hub
/// (assumption A-05: the specification allows a stored or simulated distance). Customers may also type coordinates.
/// </summary>
public static class DeliveryLocations
{
    public static readonly IReadOnlyList<DeliveryLocation> All = new List<DeliveryLocation>
    {
        new("nguyenhue", "12 Nguyen Hue, District 1", 10.7740, 106.7034),
        new("benthanh", "Ben Thanh Market, District 1", 10.7725, 106.6980),
        new("rex", "Hotel Rex, 141 Nguyen Hue, District 1", 10.7764, 106.7010),
        new("zoo", "Saigon Zoo, District 1", 10.7875, 106.7053),
        new("tandinh", "Tan Dinh Market, District 3", 10.7905, 106.6905),
        new("landmark", "Landmark 81, Binh Thanh", 10.7950, 106.7218),
        new("thaodien", "Thao Dien, Thu Duc", 10.8030, 106.7380),
        new("airport", "Tan Son Nhat Airport, Tan Binh", 10.8185, 106.6588),
        new("vincomtd", "Vincom Thu Duc", 10.8500, 106.7700),
        new("district7", "Crescent Mall, District 7", 10.7290, 106.7190),
    };

    public static DeliveryLocation? Find(string? key) => All.FirstOrDefault(l => l.Key == key);
}
