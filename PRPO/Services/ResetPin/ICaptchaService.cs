namespace PRPO.Web.Services
{
    public interface ICaptchaService
    {
        (string text, byte[] png) Generate(int length = 6);
    }
}
