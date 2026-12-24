using System;
using Microsoft.Maui.Devices.Sensors;
using Xunit;

namespace Tests
{
	public class Location_Tests
	{
		[Fact]
		public void CopyConstructorPreservesFixTimestamp()
		{
			var original = new Location(23, 45, DateTimeOffset.UnixEpoch);

			var copy = new Location(original);

			Assert.Equal(original.Timestamp, copy.Timestamp);
		}

		[Fact]
		public void ConstructorWrapsLongitudeIntoDocumentedRange()
		{
			var location = new Location(0, 181, DateTimeOffset.UnixEpoch);

			Assert.Equal(-179, location.Longitude);
		}

		[Fact]
		public void ConstructorRejectsNaNLatitude()
		{
			Assert.Throws<ArgumentOutOfRangeException>("latitude",
				() => new Location(double.NaN, 0, DateTimeOffset.UnixEpoch));
		}
	}
}
