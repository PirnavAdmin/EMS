namespace EmployeeManagementSystem.Helpers.Logistics
{
    public static class GeofenceHelper
    {
        private const double EarthRadiusMeters = 6371000.0;

        public static double CalculateDistanceMeters(
            decimal lat1,
            decimal lon1,
            decimal lat2,
            decimal lon2)
        {
            var rLat1 = DegreesToRadians((double)lat1);
            var rLon1 = DegreesToRadians((double)lon1);
            var rLat2 = DegreesToRadians((double)lat2);
            var rLon2 = DegreesToRadians((double)lon2);

            var dLat = rLat2 - rLat1;
            var dLon = rLon2 - rLon1;

            var a =
                Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(rLat1) * Math.Cos(rLat2) *
                Math.Sin(dLon / 2) * Math.Sin(dLon / 2);

            var c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
            return Math.Round(EarthRadiusMeters * c, 2);
        }

        private static double DegreesToRadians(double degrees) => degrees * (Math.PI / 180.0);
    }
}
