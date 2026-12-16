using Agrovesto.Backend.Infrastructure.Entities.Businesses;
using Agrovesto.Backend.Infrastructure.Utilities;

namespace Agrovesto.Backend.UnitTests.Utilities;

public class GeometryHelperTests
{
    [Fact]
    public void HaversineDistanceMetres_ReturnsZero_ForSameCoordinate()
    {
        Assert.Equal(0d, GeometryHelper.HaversineDistanceMetres(7.3775, 3.9470, 7.3775, 3.9470));
    }

    [Fact]
    public void HaversineDistanceMetres_ReturnsApproximateOneDegreeLatitudeDistance()
    {
        var distance = GeometryHelper.HaversineDistanceMetres(0, 0, 1, 0);

        Assert.InRange(distance, 111_000, 111_400);
    }

    [Fact]
    public void ComputePolygonArea_ReturnsZero_WhenFewerThanThreePoints()
    {
        var area = GeometryHelper.ComputePolygonArea(new List<(double lat, double lon)>
        {
            (0, 0),
            (0, 1)
        });

        Assert.Equal(0d, area);
    }

    [Fact]
    public void CalculatePolygonAreaDegrees_ReturnsOne_ForOneByOneDegreeSquare()
    {
        var area = GeometryHelper.CalculatePolygonAreaDegrees(new List<(double Lat, double Lng)>
        {
            (0, 0),
            (0, 1),
            (1, 1),
            (1, 0)
        });

        Assert.Equal(1d, area, 6);
    }

    [Fact]
    public void CalculatePolygonAreaSqMeters_ReturnsPositiveArea_ForOneByOneDegreeSquare()
    {
        var area = GeometryHelper.CalculatePolygonAreaSqMeters(new List<(double Lat, double Lng)>
        {
            (0, 0),
            (0, 1),
            (1, 1),
            (1, 0)
        });

        Assert.InRange(area, 12_000_000_000, 13_000_000_000);
    }

    [Fact]
    public void IsOverlapping_ReturnsTrue_WhenBoundingBoxesIntersect()
    {
        var existing = CreateCoordinates((1, 1), (3, 3));
        var incoming = CreateCoordinates((2, 2), (4, 4));

        Assert.True(GeometryHelper.IsOverlapping(existing, incoming));
    }

    [Fact]
    public void IsOverlapping_ReturnsFalse_WhenBoundingBoxesAreSeparate()
    {
        var existing = CreateCoordinates((1, 1), (3, 3));
        var incoming = CreateCoordinates((4, 4), (5, 5));

        Assert.False(GeometryHelper.IsOverlapping(existing, incoming));
    }

    [Fact]
    public void IsOverlapping_ReturnsFalse_WhenEitherCoordinateSetIsEmpty()
    {
        var coordinates = CreateCoordinates((1, 1), (3, 3));

        Assert.False(GeometryHelper.IsOverlapping(new List<FarmCoordinate>(), coordinates));
        Assert.False(GeometryHelper.IsOverlapping(coordinates, new List<FarmCoordinate>()));
    }

    [Fact]
    public void DegreesToRadians_Converts180DegreesToPi()
    {
        Assert.Equal(Math.PI, GeometryHelper.DegreesToRadians(180), 10);
    }

    private static List<FarmCoordinate> CreateCoordinates((double lat, double lon) first, (double lat, double lon) second) => new()
    {
        new FarmCoordinate { Latitude = first.lat, Longitude = first.lon },
        new FarmCoordinate { Latitude = second.lat, Longitude = second.lon }
    };
}
