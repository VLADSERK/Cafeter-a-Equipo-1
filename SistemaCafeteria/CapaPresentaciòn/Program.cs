namespace CapaPresentaciòn.Formularios
{
    internal static class Program
    {
        /// <summary>
        ///  The main entry point for the application.
        /// </summary>
        [STAThread]
        static void Main()
        {
            // .NET 8 solo trae UTF-8/ASCII/Latin-1: la codificación Windows-1252 que usa el PDF (RNF-12, RIU-06)
            // se registra explícitamente aquí en lugar de depender de que MySql.Data lo haga internamente.
            System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);

            // To customize application configuration such as set high DPI settings or default font,
            // see https://aka.ms/applicationconfiguration.
            ApplicationConfiguration.Initialize();
            Application.Run(new FrmLogin());
        }
    }
}