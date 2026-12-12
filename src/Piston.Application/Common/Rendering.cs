using Piston.Application.Passports;
using Piston.Application.Rentals;

namespace Piston.Application.Common;

/// <summary>Turns prepared models into PDF bytes (QuestPDF in Infrastructure). No data access, no rules.</summary>
public interface IPdfGenerator
{
    byte[] RentalAgreement(RentalAgreementModel model);

    byte[] Passport(PassportPdfModel model);

    byte[] Receipt(ReceiptModel model);

    byte[] Statement(StatementModel model);
}

/// <summary>Makes a QR code picture (PNG) of a piece of text, e.g. a passport link.</summary>
public interface IQrCodeGenerator
{
    byte[] Png(string text);
}

/// <summary>Public links into the web app (the PWA), e.g. where a buyer opens a passport.</summary>
public interface IAppLinks
{
    string PassportUrl(string token);
}
