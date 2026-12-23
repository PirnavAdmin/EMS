namespace EmployeeManagementSystem.Helpers
{
    public static class GeoHelper
    {
        public static double CalculateDistance(
     double lat1,
     double lon1,
     double lat2,
     double lon2)
        {
            return Math.Round(CalculateDistanceMeters(lat1, lon1, lat2, lon2) / 1000.0, 2); // Returns KM
        }

        public static double CalculateDistanceMeters(
            double lat1,
            double lon1,
            double lat2,
            double lon2)
        {
            const double earthRadiusMeters = 6371000.0;

            var dLat = (lat2 - lat1) * Math.PI / 180.0;
            var dLon = (lon2 - lon1) * Math.PI / 180.0;

            var a =
                Math.Sin(dLat / 2.0) * Math.Sin(dLat / 2.0)
                +
                Math.Cos(lat1 * Math.PI / 180.0)
                *
                Math.Cos(lat2 * Math.PI / 180.0)
                *
                Math.Sin(dLon / 2.0)
                *
                Math.Sin(dLon / 2.0);

            var c = 2.0 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(Math.Max(0.0, 1.0 - a)));

            return earthRadiusMeters * c;
        }

        public static bool IsValidCoordinatePair(double latitude, double longitude)
        {
            if (double.IsNaN(latitude) || double.IsInfinity(latitude) ||
                double.IsNaN(longitude) || double.IsInfinity(longitude))
            {
                return false;
            }

            if (latitude is < -90.0 or > 90.0 || longitude is < -180.0 or > 180.0)
            {
                return false;
            }

            if (Math.Abs(latitude) < 1e-9 && Math.Abs(longitude) < 1e-9)
            {
                return false;
            }

            return true;
        }
    }
}
