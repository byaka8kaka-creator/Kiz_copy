namespace KizCopy;

public sealed record Label(double Width = 30, double Height = 30, double Size = 25,
                           double X = 0, double Y = 0)
{
    public Placement Fit(int modules, int dpi)
    {
        if (modules < 1 || dpi is < 72 or > 2400
            || Width is < 5 or > 300 || Height is < 5 or > 300 || Size is < 5 or > 300
            || !double.IsFinite(Width + Height + Size + X + Y)
            || Size + 2 * Math.Abs(X) > Width || Size + 2 * Math.Abs(Y) > Height)
            throw new ArgumentException("Проверьте размер кода, этикетки и смещение.");
        double dots = dpi / 25.4;
        int pitch = (int)Math.Floor(Size * dots / modules);
        int side = pitch * modules;
        int left = (int)Math.Round((Width / 2 + X) * dots - side / 2.0);
        int top = (int)Math.Round((Height / 2 + Y) * dots - side / 2.0);
        if (pitch < 2 || left < pitch || top < pitch ||
            left + side + pitch > Math.Round(Width * dots) ||
            top + side + pitch > Math.Round(Height * dots))
            throw new ArgumentException("Нужно минимум две точки на модуль и свободное поле в один модуль.");
        return new Placement(left, top, pitch, side);
    }
}

public readonly record struct Placement(int Left, int Top, int Pitch, int Side);
