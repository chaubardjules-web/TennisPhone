using System.Collections.Generic;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace TennisPhone
{
    /// <summary>
    /// Trouve les adresses IPv4 du PC sur le réseau local.
    /// </summary>
    public static class LanAddress
    {
        /// <summary>
        /// Adresses IPv4 utilisables par un téléphone du même réseau.
        /// Dans l'ordre : le Wi-Fi créé par le PC lui-même (« Point d'accès sans fil mobile » de
        /// Windows, 192.168.137.x), le partage de connexion d'un iPhone (172.20.10.x), le Wi-Fi, les
        /// autres interfaces qui ont une passerelle, puis le reste. Les deux premiers sont des
        /// réseaux où les appareils peuvent se parler, ce qu'un Wi-Fi partagé interdit souvent.
        /// </summary>
        public static List<string> GetLanIPv4()
        {
            var ownAccessPoint = new List<string>();
            var hotspot = new List<string>();
            var wifi = new List<string>();
            var withGateway = new List<string>();
            var withoutGateway = new List<string>();

            foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up
                    || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback
                    || nic.NetworkInterfaceType == NetworkInterfaceType.Tunnel)
                {
                    continue;
                }

                IPInterfaceProperties properties = nic.GetIPProperties();
                bool hasGateway = false;
                foreach (GatewayIPAddressInformation gateway in properties.GatewayAddresses)
                {
                    if (gateway.Address.AddressFamily == AddressFamily.InterNetwork
                        && gateway.Address.ToString() != "0.0.0.0")
                    {
                        hasGateway = true;
                        break;
                    }
                }

                foreach (UnicastIPAddressInformation unicast in properties.UnicastAddresses)
                {
                    if (unicast.Address.AddressFamily != AddressFamily.InterNetwork)
                    {
                        continue;
                    }

                    string address = unicast.Address.ToString();
                    if (address.StartsWith("127.") || address.StartsWith("169.254."))
                    {
                        continue;
                    }

                    List<string> target = withoutGateway;
                    if (address.StartsWith("192.168.137."))
                    {
                        // Le PC sert de point d'accès : il n'a pas de passerelle sur ce réseau,
                        // mais c'est bien là que sont les téléphones.
                        target = ownAccessPoint;
                    }
                    else if (address.StartsWith("172.20.10."))
                    {
                        target = hotspot;
                    }
                    else if (hasGateway)
                    {
                        target = nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ? wifi : withGateway;
                    }

                    if (!target.Contains(address))
                    {
                        target.Add(address);
                    }
                }
            }

            ownAccessPoint.AddRange(hotspot);
            ownAccessPoint.AddRange(wifi);
            ownAccessPoint.AddRange(withGateway);
            ownAccessPoint.AddRange(withoutGateway);
            return ownAccessPoint;
        }
    }
}
