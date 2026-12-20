using System.IO;
using System.Text;
using NUnit.Framework;
using UnityEngine;

namespace TennisPhone.Tests
{
    public class WebSocketFramesTests
    {
        [Test]
        public void AcceptKey_MatchesRfc6455Example()
        {
            Assert.AreEqual("s3pPLMBiTxaQ9kYGzzhZRbK+xOo=",
                WebSocketFrames.ComputeAcceptKey("dGhlIHNhbXBsZSBub25jZQ=="));
        }

        [Test]
        public void ReadFrame_UnmasksClientText()
        {
            // Exemple de la RFC 6455 : « Hello » masqué.
            byte[] frame = { 0x81, 0x85, 0x37, 0xfa, 0x21, 0x3d, 0x7f, 0x9f, 0x4d, 0x51, 0x58 };

            bool read = WebSocketFrames.TryReadFrame(new MemoryStream(frame), out byte opcode, out bool final, out byte[] payload);

            Assert.IsTrue(read);
            Assert.IsTrue(final);
            Assert.AreEqual(WebSocketFrames.OpcodeText, opcode);
            Assert.AreEqual("Hello", Encoding.UTF8.GetString(payload));
        }

        [Test]
        public void EncodeText_RoundTripsThroughReader()
        {
            string text = new string('é', 300);

            byte[] frame = WebSocketFrames.EncodeText(text);
            bool read = WebSocketFrames.TryReadFrame(new MemoryStream(frame), out byte opcode, out bool _, out byte[] payload);

            Assert.IsTrue(read);
            Assert.AreEqual(WebSocketFrames.OpcodeText, opcode);
            Assert.AreEqual(text, Encoding.UTF8.GetString(payload));
        }

        [Test]
        public void ReadFrame_ReturnsFalseOnTruncatedStream()
        {
            byte[] truncated = { 0x81, 0x85, 0x37, 0xfa };

            Assert.IsFalse(WebSocketFrames.TryReadFrame(new MemoryStream(truncated), out byte _, out bool _, out byte[] _));
        }
    }

    public class SensorSampleTests
    {
        [Test]
        public void TryParse_ReadsAllFields()
        {
            bool parsed = SensorSample.TryParse("m,1234.5,1,2,3,4,5,6,7,8,9,10,11,12", 42.0, out SensorSample sample);

            Assert.IsTrue(parsed);
            Assert.AreEqual(1234.5, sample.PhoneTimeMs, 1e-9);
            Assert.AreEqual(42.0, sample.ServerTimeMs, 1e-9);
            Assert.AreEqual(new Vector3(1f, 2f, 3f), sample.Acceleration);
            Assert.AreEqual(new Vector3(4f, 5f, 6f), sample.AccelerationWithGravity);
            Assert.AreEqual(new Vector3(7f, 8f, 9f), sample.RotationRate);
            Assert.AreEqual(new Vector3(10f, 11f, 12f), sample.Orientation);
        }

        [TestCase("")]
        [TestCase("x,1,2,3")]
        [TestCase("m,1,2,3")]
        [TestCase("m,1,2,3,4,5,6,7,8,9,10,11,douze")]
        [TestCase("m,1,2,3,4,5,6,7,8,9,10,11,NaN")]
        public void TryParse_RejectsMalformedLines(string line)
        {
            Assert.IsFalse(SensorSample.TryParse(line, 0.0, out SensorSample _));
        }
    }

    public class DeviceOrientationMathTests
    {
        static void AssertDirection(Vector3 expected, Vector3 actual)
        {
            Assert.Less(Vector3.Distance(expected, actual), 1e-4f, "attendu " + expected + ", obtenu " + actual);
        }

        [Test]
        public void FlatPhone_IsIdentity()
        {
            Quaternion rotation = DeviceOrientationMath.ToUnityRotation(Vector3.zero);

            AssertDirection(Vector3.forward, rotation * Vector3.forward);
            AssertDirection(Vector3.up, rotation * Vector3.up);
        }

        [Test]
        public void UprightPhone_TopPointsUp()
        {
            // beta = 90° : téléphone debout, écran face à l'utilisateur.
            Quaternion rotation = DeviceOrientationMath.ToUnityRotation(new Vector3(0f, 90f, 0f));

            AssertDirection(Vector3.up, rotation * Vector3.forward);
            AssertDirection(Vector3.back, rotation * Vector3.up);
        }

        [Test]
        public void QuarterTurnLeft_TopPointsWest()
        {
            // alpha = 90° : rotation d'un quart de tour dans le sens inverse des aiguilles, vue de dessus.
            Quaternion rotation = DeviceOrientationMath.ToUnityRotation(new Vector3(90f, 0f, 0f));

            AssertDirection(Vector3.left, rotation * Vector3.forward);
            AssertDirection(Vector3.up, rotation * Vector3.up);
        }
    }

    public class QrCodeTests
    {
        [Test]
        public void Encode_PicksSmallestVersion()
        {
            Assert.AreEqual(21, QrCode.Encode("bonjour").GetLength(0));
            Assert.AreEqual(25, QrCode.Encode("https://192.168.144.64:8443/").GetLength(0));
        }

        [Test]
        public void Encode_DrawsFinderPatterns()
        {
            bool[,] modules = QrCode.Encode("https://192.168.1.20:8443/");
            int size = modules.GetLength(0);

            // Coins extérieurs et centres sombres, anneau intermédiaire clair.
            Assert.IsTrue(modules[0, 0]);
            Assert.IsFalse(modules[1, 1]);
            Assert.IsTrue(modules[3, 3]);
            Assert.IsTrue(modules[0, size - 1]);
            Assert.IsTrue(modules[3, size - 4]);
            Assert.IsTrue(modules[size - 1, 0]);
            Assert.IsTrue(modules[size - 4, 3]);

            // Module toujours sombre.
            Assert.IsTrue(modules[size - 8, 8]);
        }

        [Test]
        public void Encode_RejectsTooLongText()
        {
            Assert.Throws<System.ArgumentException>(() => QrCode.Encode(new string('a', QrCode.MaxBytes + 1)));
        }

        // Un code doit se relire, quelle que soit sa taille : le code du Wi-Fi est plus long que
        // celui de la manette et sort dans une version plus grande.
        [TestCase("bonjour", 21)]
        [TestCase("https://192.168.137.1:8443/", 25)]
        [TestCase("WIFI:T:WPA;S:CHAUBY 9642;P:abcd1234;;", 29)]
        [TestCase("WIFI:T:WPA;S:Un nom de reseau assez long;P:un-mot-de-passe-plutot-long;;", 33)]
        [TestCase("WIFI:T:WPA;S:Un nom de reseau vraiment tres long 01;P:un-mot-de-passe-de-quarante-caracteres-00;;", 37)]
        public void Encode_ReadsBack(string text, int size)
        {
            bool[,] modules = QrCode.Encode(text);
            Assert.AreEqual(size, modules.GetLength(0));
            Assert.AreEqual(text, Decode(modules));
        }

        // Lecture d'un code selon la norme (niveau de correction L, un seul bloc, mode octets),
        // écrite sans rien reprendre de l'encodeur du jeu.
        static string Decode(bool[,] modules)
        {
            int size = modules.GetLength(0);
            int version = (size - 17) / 4;

            // Les 15 bits de format, autour du repère en haut à gauche.
            int format = 0;
            for (int i = 0; i <= 5; i++)
            {
                format |= (modules[i, 8] ? 1 : 0) << i;
            }

            format |= (modules[7, 8] ? 1 : 0) << 6;
            format |= (modules[8, 8] ? 1 : 0) << 7;
            format |= (modules[8, 7] ? 1 : 0) << 8;
            for (int i = 9; i < 15; i++)
            {
                format |= (modules[8, 14 - i] ? 1 : 0) << i;
            }

            format ^= 0x5412;
            Assert.AreEqual(1, format >> 13, "niveau de correction L attendu");
            int mask = (format >> 10) & 7;

            // Modules qui ne portent pas de données.
            var reserved = new bool[size, size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool finder = (x <= 8 && y <= 8) || (x >= size - 8 && y <= 8) || (x <= 8 && y >= size - 8);
                    bool timing = x == 6 || y == 6;
                    bool alignment = version >= 2 && Mathf.Abs(x - (size - 7)) <= 2 && Mathf.Abs(y - (size - 7)) <= 2;
                    reserved[y, x] = finder || timing || alignment;
                }
            }

            // Parcours en zigzag, deux colonnes à la fois, depuis le coin en bas à droite.
            var bits = new System.Collections.Generic.List<bool>();
            for (int right = size - 1; right >= 1; right -= 2)
            {
                if (right == 6)
                {
                    right = 5;
                }

                for (int vertical = 0; vertical < size; vertical++)
                {
                    for (int j = 0; j < 2; j++)
                    {
                        int x = right - j;
                        bool upward = ((right + 1) & 2) == 0;
                        int y = upward ? size - 1 - vertical : vertical;
                        if (!reserved[y, x])
                        {
                            bits.Add(modules[y, x] ^ Masked(mask, x, y));
                        }
                    }
                }
            }

            int position = 0;
            System.Func<int, int> read = count =>
            {
                int value = 0;
                for (int i = 0; i < count; i++)
                {
                    value = (value << 1) | (bits[position++] ? 1 : 0);
                }

                return value;
            };

            Assert.AreEqual(4, read(4), "mode octets attendu");
            int length = read(8);
            var data = new byte[length];
            for (int i = 0; i < length; i++)
            {
                data[i] = (byte)read(8);
            }

            return Encoding.UTF8.GetString(data);
        }

        static bool Masked(int mask, int x, int y)
        {
            switch (mask)
            {
                case 0:
                    return (x + y) % 2 == 0;
                case 1:
                    return y % 2 == 0;
                case 2:
                    return x % 3 == 0;
                case 3:
                    return (x + y) % 3 == 0;
                case 4:
                    return (x / 3 + y / 2) % 2 == 0;
                case 5:
                    return x * y % 2 + x * y % 3 == 0;
                case 6:
                    return (x * y % 2 + x * y % 3) % 2 == 0;
                default:
                    return ((x + y) % 2 + x * y % 3) % 2 == 0;
            }
        }
    }

    public class SeatBookTests
    {
        static readonly System.Func<string, bool> Awake = phone => false;
        static readonly System.Func<string, bool> Asleep = phone => true;

        [Test]
        public void NewPhones_FillSeatsInOrder()
        {
            var seats = new SeatBook<string>(4);
            Assert.AreEqual(0, seats.Assign("a", "ida", "10.0.0.1", 0.0, Awake, out _));
            Assert.AreEqual(1, seats.Assign("b", "idb", "10.0.0.2", 0.0, Awake, out _));
            Assert.AreEqual(2, seats.Assign("c", "idc", "10.0.0.3", 0.0, Awake, out _));
        }

        [Test]
        public void ReturningPhone_GetsItsSeatBack()
        {
            var seats = new SeatBook<string>(4);
            seats.Assign("a", "ida", "10.0.0.1", 0.0, Awake, out _);
            seats.Assign("b", "idb", "10.0.0.2", 0.0, Awake, out _);
            seats.Leave("a", 1000.0, false);
            Assert.AreEqual(0, seats.Assign("a2", "ida", "10.0.0.9", 5000.0, Awake, out string replaced));
            Assert.IsNull(replaced);
        }

        // Le cas du joueur : le même iPhone revient avec un autre identifiant (second onglet,
        // navigation privée). Il doit reprendre la place 1, pas devenir « joueur 2 ».
        [Test]
        public void SamePhoneWithNewId_TakesOverItsSleepingTab()
        {
            var seats = new SeatBook<string>(4);
            seats.Assign("onglet1", "ida", "192.168.137.133", 0.0, Awake, out _);
            Assert.AreEqual(0, seats.Assign("onglet2", "idb", "192.168.137.133", 2000.0, Asleep, out string replaced));
            Assert.AreEqual("onglet1", replaced);
            Assert.AreEqual("onglet2", seats.Holder(0));
        }

        [Test]
        public void SamePhoneWithNewId_TakesItsEmptySeat()
        {
            var seats = new SeatBook<string>(4);
            seats.Assign("onglet1", "ida", "192.168.137.133", 0.0, Awake, out _);
            seats.Leave("onglet1", 1000.0, false);
            Assert.AreEqual(0, seats.Assign("onglet2", "idb", "192.168.137.133", 2000.0, Awake, out _));
        }

        // Deux téléphones actifs qui partagent une adresse (réseau qui les masque) restent deux joueurs.
        [Test]
        public void SameAddressButAwake_GetsAnotherSeat()
        {
            var seats = new SeatBook<string>(4);
            seats.Assign("a", "ida", "10.0.0.1", 0.0, Awake, out _);
            Assert.AreEqual(1, seats.Assign("b", "idb", "10.0.0.1", 2000.0, Awake, out string replaced));
            Assert.IsNull(replaced);
        }

        // Les faux téléphones d'essai tournent sur le PC : pas d'adresse, jamais confondus.
        [Test]
        public void NoAddress_NeverMatchesByAddress()
        {
            var seats = new SeatBook<string>(4);
            seats.Assign("a", "ida", null, 0.0, Asleep, out _);
            Assert.AreEqual(1, seats.Assign("b", "idb", null, 2000.0, Asleep, out _));
        }

        [Test]
        public void EmptySeat_IsReservedThenFreed()
        {
            var seats = new SeatBook<string>(4);
            seats.Assign("a", "ida", "10.0.0.1", 0.0, Awake, out _);
            seats.Leave("a", 1000.0, false);

            // Tout de suite après : la place 1 attend encore son joueur.
            Assert.AreEqual(1, seats.Assign("b", "idb", "10.0.0.2", 2000.0, Awake, out _));
            seats.Leave("b", 3000.0, true);

            // Bien plus tard : elle est libre pour le suivant.
            double later = 1000.0 + SeatBook<string>.DefaultReserveMs + 1.0;
            Assert.AreEqual(0, seats.Assign("c", "idc", "10.0.0.3", later, Awake, out _));
        }

        [Test]
        public void SeatsMoveDown_OnceALowerSeatIsFree()
        {
            var seats = new SeatBook<string>(4);
            seats.Assign("a", "ida", "10.0.0.1", 0.0, Awake, out _);
            seats.Assign("b", "idb", "10.0.0.2", 0.0, Awake, out _);
            Assert.AreEqual(-1, seats.NextToMoveDown(500.0));

            seats.Leave("a", 1000.0, false);
            Assert.AreEqual(-1, seats.NextToMoveDown(2000.0), "la place 1 est encore réservée");

            double later = 1000.0 + SeatBook<string>.DefaultReserveMs + 1.0;
            Assert.AreEqual(1, seats.NextToMoveDown(later));

            // Le jeu fait revenir ce téléphone : il oublie sa place et prend la première libre.
            seats.Leave("b", later, true);
            Assert.AreEqual(0, seats.Assign("b2", "idb", "10.0.0.2", later + 1000.0, Awake, out _));
            Assert.AreEqual(-1, seats.NextToMoveDown(later + 2000.0));
        }

        [Test]
        public void FullHouse_RefusesAFifthPhone()
        {
            var seats = new SeatBook<string>(4);
            for (int i = 0; i < 4; i++)
            {
                Assert.AreEqual(i, seats.Assign("p" + i, "id" + i, "10.0.0." + i, 0.0, Awake, out _));
            }

            Assert.AreEqual(-1, seats.Assign("p4", "id4", "10.0.0.4", 0.0, Awake, out _));
        }
    }

    public class AccessPointTests
    {
        [Test]
        public void JoinCode_FollowsTheWifiFormat()
        {
            Assert.AreEqual("WIFI:T:WPA;S:CHAUBY 9642;P:abcd1234;;", AccessPoint.BuildJoinCode("CHAUBY 9642", "abcd1234"));
        }

        [Test]
        public void JoinCode_EscapesSpecialCharacters()
        {
            Assert.AreEqual("WIFI:T:WPA;S:Chez moi\\; 2\\,4;P:a\\:b\\\\c\\\"d;;", AccessPoint.BuildJoinCode("Chez moi; 2,4", "a:b\\c\"d"));
        }

        [Test]
        public void JoinCode_NeedsNameAndPassword()
        {
            Assert.IsNull(AccessPoint.BuildJoinCode(null, "abcd1234"));
            Assert.IsNull(AccessPoint.BuildJoinCode("CHAUBY 9642", string.Empty));
        }
    }
}
