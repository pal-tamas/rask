/*
## The test

`Mail.Fake()` keeps what would have been sent.
*/

using Shop.Features.Orders;
using Shop.Features.Shared;

namespace Shop.Tests.Features.Orders;

public sealed class SendReceiptTests
{
    [Fact]
    public async Task A_receipt_goes_out_once_however_often_the_job_runs()
    {
        await using var database = await TestDatabase.Start();
        User.SignIn("ann");
        using var mail = Mail.Fake();
        var order = await Arrange.PlacedOrder();

        await new SendReceiptHandler().Handle(new SendReceipt(order.Id));
        await new SendReceiptHandler().Handle(new SendReceipt(order.Id));

        mail.Sent().To("ada@example.com").Once();
    }
}

/*
## Run it

```bash
rask db add AddOrderReceipt
rask dev
```

Press the button and look into the folder `mail-pickup`: without a mail server every mail is a file there. A server is named in
`appsettings.json`, its password in the environment as `Rask__Mail__Smtp__Password`:

```json
{ "Rask": { "Mail": { "From": "shop@example.com", "Smtp": { "Host": "smtp.example.com", "Port": 587, "User": "shop" } } } }
```

## The common mistake

Sending the mail from the page. The reader waits for the mail server, and when it is down the order fails with it.

Next: [a list that is asked for all the time](https://rask.sh/docs/guides/06-cache/). More on mail:
[mail](https://rask.sh/docs/guides/mail/).
*/
