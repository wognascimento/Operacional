using Operacional.DataBase;

var hoje = new DateTime(2026, 12, 12);
void Verificar(DateTime? inicio, DateTime agora, DateTime esperado)
{
    var atual = DataRomaneioDesmontagem.Resolver(inicio, agora);
    if (atual != esperado) throw new Exception($"Esperado {esperado:O}, obtido {atual:O}");
}
Verificar(null, hoje, new DateTime(2026, 12, 31));
Verificar(null, new DateTime(2027, 1, 1), new DateTime(2027, 12, 31));
Verificar(new DateTime(2027, 1, 10, 15, 30, 0), hoje, new DateTime(2027, 1, 10));
Verificar(new DateTime(2025, 12, 20), hoje, new DateTime(2025, 12, 20));
Console.WriteLine("PASS: data informada, remocao de horario, fallback anual e virada do ano.");
