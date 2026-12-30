using CemsHub.Domain;

namespace CemsHub.Infrastructure;

public static class Seeder
{
    public static List<Subscriber> Create()
    {
        var rows = new[]
        {
            "Ahmad Faizal bin Ismail|faizal@example.com|Universiti Malaya|012-345 6789|0|SS-S",
            "Nur Aisyah binti Rahman|aisyah@example.com|Syarikat Maju Sdn Bhd|013-228 4410|0|SO-S",
            "Tan Wei Ming|weiming@example.com|Universiti Sains Malaysia|016-702 1185|0|-S-S",
            "Lim Mei Ling|meiling@example|Teguh Holdings Bhd|017-555 0192|1|S--S",
            "Priya a/p Subramaniam|priya@example.com|Universiti Kebangsaan Malaysia|019-876 2231|0|--SS",
            "Arjun a/l Muthusamy|info@example.com|Cahaya Digital Sdn Bhd|011-2345 6780|0|-S--",
            "Siti Nurhaliza binti Omar|siti@example.com|Universiti Teknologi Malaysia|014-909 3321|2|OOOO",
            "Wong Kar Yee|karyee@gmial.com|Bintang Logistics Sdn Bhd|018-443 7702|0|S---",
            "Muhammad Hafiz bin Abdullah|hafiz@example.com|Universiti Putra Malaysia|012-618 9043|1|--SS",
            "Kavitha a/p Raj|kavitha@example.com|Seri Murni Consulting|016-330 5528|0|SS-O"
        };
        return rows.Select(r =>
        {
            var p = r.Split('|');
            var s = new Subscriber
            {
                Id = Guid.NewGuid(),
                FullName = p[0],
                Email = p[1],
                Organisation = p[2],
                Phone = p[3],
                Status = (UserStatus)int.Parse(p[4])
            };
            for (var i = 0; i < 4; i++)
                s.Items[(SubscriptionItem)i] = p[5][i] switch
                {
                    'S' => ItemState.Subscribed,
                    'O' => ItemState.OptedOut,
                    _ => ItemState.NotSelected
                };
            return s;
        }).ToList();
    }
}
