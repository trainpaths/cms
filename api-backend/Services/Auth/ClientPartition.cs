using System.Net;
using System.Net.Sockets;

namespace api_backend.Services.Auth;

/// <summary>
/// The rate-limit bucket of a client address. IPv6: the /64, the smallest network a provider hands out; one visitor owns
/// all 2^64 addresses in it, so a bucket per address would be no limit at all.
/// </summary>
public static class ClientPartition
{
	public static string Of(IPAddress? address)
	{
		if (address is null) return "unknown";
		if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
		if (address.AddressFamily != AddressFamily.InterNetworkV6) return address.ToString();
		var bytes = address.GetAddressBytes();
		Array.Clear(bytes, 8, 8);
		return $"{new IPAddress(bytes)}/64";
	}
}
