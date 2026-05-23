namespace LocadoraAPI.Helpers;

public static class CpfHelper
{
    public static bool Validar(string cpf)
    {
        if (string.IsNullOrWhiteSpace(cpf)) return false;

        // Limpa o CPF (remove tudo que não for número)
        string valor = new string(cpf.Where(char.IsDigit).ToArray());

        if (valor.Length != 11) return false;

        // Impede CPFs com todos os números iguais (ex: 11111111111)
        if (new string(valor[0], 11) == valor) return false;

        int[] multiplicador1 = new int[9] { 10, 9, 8, 7, 6, 5, 4, 3, 2 };
        int[] multiplicador2 = new int[10] { 11, 10, 9, 8, 7, 6, 5, 4, 3, 2 };

        string tempCpf = valor.Substring(0, 9);
        int soma = 0;

        for (int i = 0; i < 9; i++)
            soma += int.Parse(tempCpf[i].ToString()) * multiplicador1[i];

        int resto = soma % 11;
        if (resto < 2) resto = 0;
        else resto = 11 - resto;

        string digito = resto.ToString();
        tempCpf = tempCpf + digito;
        soma = 0;
        for (int i = 0; i < 10; i++)
            soma += int.Parse(tempCpf[i].ToString()) * multiplicador2[i];

        resto = soma % 11;
        if (resto < 2) resto = 0;
        else resto = 11 - resto;

        digito = digito + resto.ToString();

        return valor.EndsWith(digito);
    }
}
