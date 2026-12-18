

using System.Security.Cryptography;

using System.Text;

namespace EMS.ActivityAgent;

// Device credential protected with Windows DPAPI (CurrentUser): only this Windows

// account on this computer can decrypt it. Never written in plain text.

public class DeviceTokenStorage

{

    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("PeopleHRSync.ActivityAgent.v1");

    private readonly string _tokenPath;

    public DeviceTokenStorage()

    {

        Directory.CreateDirectory(AgentEnvironment.DataDirectory);

        _tokenPath = Path.Combine(AgentEnvironment.DataDirectory, "device.dat");

    }

    public bool HasToken => File.Exists(_tokenPath);

    public void SaveToken(string token)

    {

        byte[] encryptedBytes = ProtectedData.Protect(

            Encoding.UTF8.GetBytes(token),

            Entropy,

            DataProtectionScope.CurrentUser);

        string temp = _tokenPath + ".tmp";

        File.WriteAllBytes(temp, encryptedBytes);

        File.Move(temp, _tokenPath, overwrite: true);

    }

    public string? ReadToken()

    {

        if (!File.Exists(_tokenPath))

            return null;

        try

        {

            byte[] encryptedBytes = File.ReadAllBytes(_tokenPath);

            try

            {

                return Encoding.UTF8.GetString(ProtectedData.Unprotect(

                    encryptedBytes, Entropy, DataProtectionScope.CurrentUser));

            }

            catch (CryptographicException)

            {

                // Files written by the earlier agent version used no entropy.

                return Encoding.UTF8.GetString(ProtectedData.Unprotect(

                    encryptedBytes, null, DataProtectionScope.CurrentUser));

            }

        }

        catch

        {

            return null;

        }

    }

    public void DeleteToken()

    {

        if (File.Exists(_tokenPath))

            File.Delete(_tokenPath);

    }

}

