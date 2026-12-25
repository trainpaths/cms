using System.Net;
using api_backend.Services.Auth;
using AwesomeAssertions;

namespace api_backend.Tests.Unit.Services;

public class ClientPartitionTests
{
	[Theory]
	[InlineData("203.0.113.7", "203.0.113.7")]
	[InlineData("::ffff:203.0.113.7", "203.0.113.7")]
	[InlineData("2001:db8:1:2::1", "2001:db8:1:2::/64")]
	[InlineData("2001:db8:1:2:ffff:ffff:ffff:ffff", "2001:db8:1:2::/64")]
	[InlineData("2001:db8:1:3::1", "2001:db8:1:3::/64")]
	public void Of_GroupsIpv6ByNetwork(string address, string partition) =>
		ClientPartition.Of(IPAddress.Parse(address)).Should().Be(partition);

	[Fact]
	public void Of_NoAddress() => ClientPartition.Of(null).Should().Be("unknown");
}
