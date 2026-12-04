using AllTech.Shared.Http;
namespace AllTech.Identity.Implementation.Interfaces;

public interface IPasswordHasher
{
    string Hash(string password);
    bool Verify(string password, string hash);
}