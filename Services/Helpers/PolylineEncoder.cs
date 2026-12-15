using NetTopologySuite.Geometries;
using System.Text;

namespace Services.Helpers
{
    public static class PolylineEncoder
    {
        public static string Encode(Geometry? geometry)
        {
            if (geometry is null || geometry.IsEmpty)
            {
                return string.Empty;
            }

            var coordinates = geometry.Coordinates;
            var result = new StringBuilder(coordinates.Length * 4);

            var prevLat = 0;
            var prevLng = 0;

            foreach (var coord in coordinates)
            {
                var lat = (int)Math.Round(coord.Y * 1e5, MidpointRounding.AwayFromZero);
                var lng = (int)Math.Round(coord.X * 1e5, MidpointRounding.AwayFromZero);

                EncodeValue(lat - prevLat, result);
                EncodeValue(lng - prevLng, result);

                prevLat = lat;
                prevLng = lng;
            }

            return result.ToString();
        }

        private static void EncodeValue(int value, StringBuilder sb)
        {
            var v = value < 0 ? ~(value << 1) : (value << 1);

            while (v >= 0x20)
            {
                sb.Append((char)((0x20 | (v & 0x1f)) + 63));
                v >>= 5;
            }

            sb.Append((char)(v + 63));
        }
    }
}
