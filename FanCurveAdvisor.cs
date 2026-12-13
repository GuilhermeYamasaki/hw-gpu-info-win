using System;
using System.Collections.Generic;
using System.Globalization;

namespace HwGpuMonitor
{
    public enum FanProfile
    {
        Silencioso,
        Equilibrado,
        Frio
    }

    public sealed class FanCurvePoint
    {
        public int TempC { get; set; }
        public int SpeedPct { get; set; }

        public FanCurvePoint(int tempC, int speedPct)
        {
            TempC = tempC;
            SpeedPct = speedPct;
        }
    }

    public sealed class FanCurve
    {
        public FanCurvePoint[] Points { get; private set; }
        public bool FromDriver { get; private set; }

        public FanCurve(FanCurvePoint[] points, bool fromDriver)
        {
            Points = points;
            FromDriver = fromDriver;
        }

        public FanCurve Clone()
        {
            var copy = new FanCurvePoint[Points.Length];
            for (int i = 0; i < Points.Length; i++)
                copy[i] = new FanCurvePoint(Points[i].TempC, Points[i].SpeedPct);
            return new FanCurve(copy, FromDriver);
        }

        public double InterpolateSpeed(double tempC)
        {
            if (Points == null || Points.Length == 0) return 50.0;
            if (tempC <= Points[0].TempC) return Points[0].SpeedPct;
            if (tempC >= Points[Points.Length - 1].TempC) return Points[Points.Length - 1].SpeedPct;

            for (int i = 0; i < Points.Length - 1; i++)
            {
                var a = Points[i];
                var b = Points[i + 1];
                if (tempC >= a.TempC && tempC <= b.TempC)
                {
                    if (b.TempC == a.TempC) return b.SpeedPct;
                    double ratio = (tempC - a.TempC) / (double)(b.TempC - a.TempC);
                    return a.SpeedPct + ratio * (b.SpeedPct - a.SpeedPct);
                }
            }
            return Points[Points.Length - 1].SpeedPct;
        }
    }

    public sealed class FanCurveRecommendation
    {
        public FanProfile Profile { get; set; }
        public int TargetHotspotP95 { get; set; }
        public FanCurve CurrentCurve { get; set; }
        public FanCurve SuggestedCurve { get; set; }
        public int TotalSessions { get; set; }
        public int SessionsUsed { get; set; }
        public bool UsedShortSessionsFallback { get; set; }
        public bool FanPctEstimated { get; set; }
        public double? ObservedHotspotAvg { get; set; }
        public double? ObservedHotspotP95 { get; set; }
        public double? ObservedHotspotMax { get; set; }
        public double? ObservedHotspotStd { get; set; }
        public double? ObservedFanPctP95 { get; set; }
        public string Summary { get; set; }
        public string Note { get; set; }
    }

    public static class FanCurveAdvisor
    {
        private static FanCurve DefaultBaselineCurve()
        {
            return new FanCurve(new[]
            {
                new FanCurvePoint(40, 25),
                new FanCurvePoint(55, 38),
                new FanCurvePoint(70, 52),
                new FanCurvePoint(82, 68),
                new FanCurvePoint(95, 100),
            }, false);
        }

        private static int Clamp(int val, int min, int max)
        {
            if (val < min) return min;
            if (val > max) return max;
            return val;
        }

        private static double? GetNestedDouble(Dictionary<string, object> rec, string section, string key)
        {
            object secObj;
            if (!rec.TryGetValue(section, out secObj)) return null;
            var dict = secObj as Dictionary<string, object>;
            if (dict == null) return null;
            object val;
            if (!dict.TryGetValue(key, out val) || val == null) return null;
            try { return Convert.ToDouble(val, CultureInfo.InvariantCulture); }
            catch { return null; }
        }

        private static int GetInt(Dictionary<string, object> rec, string key)
        {
            object val;
            if (!rec.TryGetValue(key, out val) || val == null) return 0;
            try { return Convert.ToInt32(val, CultureInfo.InvariantCulture); }
            catch { return 0; }
        }

        public static int GetTargetHotspotP95(FanProfile profile)
        {
            switch (profile)
            {
                case FanProfile.Silencioso: return 83;
                case FanProfile.Frio: return 72;
                default: return 78;
            }
        }

        public static FanCurveRecommendation Suggest(
            FanCurve currentCurveFromDriver,
            List<Dictionary<string, object>> history,
            FanProfile profile)
        {
            FanCurve current = currentCurveFromDriver != null ? currentCurveFromDriver.Clone() : DefaultBaselineCurve();
            int targetP95 = GetTargetHotspotP95(profile);
            var rec = new FanCurveRecommendation
            {
                Profile = profile,
                TargetHotspotP95 = targetP95,
                CurrentCurve = current,
                TotalSessions = history != null ? history.Count : 0
            };

            // 1. Filtra até 10 sessões mais recentes com carga relevante (>= 3 min)
            var selected = new List<Dictionary<string, object>>();
            if (history != null)
            {
                foreach (var item in history)
                {
                    if (selected.Count >= 10) break;
                    int dur = GetInt(item, "duration_sec");
                    double? jP95 = GetNestedDouble(item, "temp_junction_c", "p95") ?? GetNestedDouble(item, "temp_junction_c", "max");
                    double? busy = GetNestedDouble(item, "gpu_busy_percent", "avg");
                    double? pwr = GetNestedDouble(item, "power_watts", "avg");
                    bool heavy = (busy.HasValue && busy.Value >= 50.0)
                        || (pwr.HasValue && pwr.Value >= 80.0)
                        || (jP95.HasValue && jP95.Value >= 65.0);
                    if (dur >= 180 && jP95.HasValue && heavy)
                        selected.Add(item);
                }

                // Fallback: sessões mais curtas (>= 30s) com temperatura de jogo
                if (selected.Count == 0)
                {
                    foreach (var item in history)
                    {
                        if (selected.Count >= 10) break;
                        int dur = GetInt(item, "duration_sec");
                        double? jP95 = GetNestedDouble(item, "temp_junction_c", "p95") ?? GetNestedDouble(item, "temp_junction_c", "max");
                        if (dur >= 30 && jP95.HasValue && jP95.Value >= 55.0)
                            selected.Add(item);
                    }
                    if (selected.Count > 0)
                        rec.UsedShortSessionsFallback = true;
                }
            }

            rec.SessionsUsed = selected.Count;

            // Sem histórico suficiente: sugere ajuste base seguro relativo à curva atual
            if (selected.Count == 0)
            {
                rec.SuggestedCurve = BuildNoHistorySuggestion(current, profile);
                rec.Summary = string.Format(
                    "Sem sessões de jogos no histórico ainda — exibindo curva base sugerida para o perfil {0}.",
                    profile);
                rec.Note = "Jogue 2 a 3 partidas na Steam para o algoritmo calibrar os 5 pontos com o comportamento térmico real do seu gabinete.";
                return rec;
            }

            // 2. Agrega métricas reais das sessões selecionadas
            double sumAvg = 0, sumP95 = 0, sumStd = 0, sumFanPct = 0;
            int cntAvg = 0, cntP95 = 0, cntStd = 0, cntFanPct = 0;
            double maxHotspot = 0;

            foreach (var item in selected)
            {
                double? avg = GetNestedDouble(item, "temp_junction_c", "avg");
                double? p95 = GetNestedDouble(item, "temp_junction_c", "p95") ?? GetNestedDouble(item, "temp_junction_c", "max");
                double? mx = GetNestedDouble(item, "temp_junction_c", "max");
                double? std = GetNestedDouble(item, "temp_junction_c", "std_dev");
                double? fanPct = GetNestedDouble(item, "fan_pwm_percent", "p95") ?? GetNestedDouble(item, "fan_pwm_percent", "max");

                if (avg.HasValue) { sumAvg += avg.Value; cntAvg++; }
                if (p95.HasValue) { sumP95 += p95.Value; cntP95++; }
                if (mx.HasValue && mx.Value > maxHotspot) maxHotspot = mx.Value;
                if (std.HasValue) { sumStd += std.Value; cntStd++; }
                if (fanPct.HasValue) { sumFanPct += fanPct.Value; cntFanPct++; }
            }

            double obsAvg = cntAvg > 0 ? sumAvg / cntAvg : (sumP95 / Math.Max(1, cntP95)) - 6.0;
            double obsP95 = cntP95 > 0 ? sumP95 / cntP95 : obsAvg + 6.0;
            double obsStd = cntStd > 0 ? sumStd / cntStd : 0.0;
            double obsFanPct;
            if (cntFanPct > 0)
            {
                obsFanPct = sumFanPct / cntFanPct;
            }
            else
            {
                obsFanPct = current.InterpolateSpeed(obsP95);
                rec.FanPctEstimated = true;
            }

            rec.ObservedHotspotAvg = obsAvg;
            rec.ObservedHotspotP95 = obsP95;
            rec.ObservedHotspotMax = maxHotspot > 0 ? (double?)maxHotspot : null;
            rec.ObservedHotspotStd = cntStd > 0 ? (double?)obsStd : null;
            rec.ObservedFanPctP95 = obsFanPct;

            // 3. Controle proporcional conservador (1.5% por °C de erro, travado em ±15%)
            double deltaT = obsP95 - targetP95;
            int speedDelta = 0;
            if (Math.Abs(deltaT) > 1.5)
            {
                speedDelta = Clamp((int)Math.Round(deltaT * 1.5), -15, 15);
            }

            int floorSpeed = Math.Max(20, Math.Min(30, current.Points[0].SpeedPct));
            var sug = current.Clone();

            // P1: idle / piso silencioso
            sug.Points[0].TempC = Clamp(current.Points[0].TempC, 35, 50);
            sug.Points[0].SpeedPct = Clamp(
                current.Points[0].SpeedPct + (speedDelta < 0 ? Math.Max(-5, speedDelta / 3) : 0),
                floorSpeed, 35);

            // P2: transição para carga leve
            sug.Points[1].TempC = Clamp(current.Points[1].TempC, 50, 62);
            sug.Points[1].SpeedPct = Clamp(
                current.Points[1].SpeedPct + (int)Math.Round(speedDelta * 0.4),
                floorSpeed + 5, 60);

            // P3: faixa da média de Hotspot em jogo (se está quente, não empurra a temp para a direita)
            int blendedT3 = (int)Math.Round((current.Points[2].TempC * 0.5) + (obsAvg * 0.5));
            int targetT3 = Clamp(speedDelta > 0 ? Math.Min(current.Points[2].TempC, blendedT3) : blendedT3, 64, 78);
            sug.Points[2].TempC = targetT3;
            sug.Points[2].SpeedPct = Clamp(
                current.Points[2].SpeedPct + (int)Math.Round(speedDelta * 0.85),
                floorSpeed + 10, 82);

            // P4: faixa do Hotspot P95 em jogo (se está quente, não empurra a temp para a direita)
            int blendedT4 = (int)Math.Round((current.Points[3].TempC * 0.5) + (obsP95 * 0.5));
            int targetT4 = Clamp(speedDelta > 0 ? Math.Min(current.Points[3].TempC, blendedT4) : blendedT4, 76, 88);
            sug.Points[3].TempC = targetT4;
            sug.Points[3].SpeedPct = Clamp(
                current.Points[3].SpeedPct + speedDelta,
                floorSpeed + 15, 92);

            // P5: teto de segurança
            sug.Points[4].TempC = Clamp(current.Points[4].TempC, 92, 98);
            sug.Points[4].SpeedPct = Math.Max(95, current.Points[4].SpeedPct);

            // Suavização se ±σ de temperatura estiver alto (evita efeito sanfona na fan)
            bool smoothed = false;
            if (obsStd >= 4.0)
            {
                int linearMid = (sug.Points[1].SpeedPct + sug.Points[3].SpeedPct) / 2;
                sug.Points[2].SpeedPct = (int)Math.Round(sug.Points[2].SpeedPct * 0.6 + linearMid * 0.4);
                smoothed = true;
            }

            EnforceValidAdrenalinCurve(sug, floorSpeed);
            rec.SuggestedCurve = sug;

            // Diagnóstico legível
            string actionTxt;
            if (speedDelta > 0)
                actionTxt = string.Format("acima do alvo ({0} °C) → sugerido subir a curva em até +{1}%.", targetP95, speedDelta);
            else if (speedDelta < 0)
                actionTxt = string.Format("abaixo do alvo ({0} °C) → há folga térmica para reduzir em até {1}% e diminuir ruído.", targetP95, speedDelta);
            else
                actionTxt = string.Format("já está bem alinhado ao alvo ({0} °C) — ajustes mínimos.", targetP95);

            rec.Summary = string.Format(
                CultureInfo.InvariantCulture,
                "Baseado em {0} {1}: Hotspot P95 médio de {2:0.0} °C (Fan ~{3:0}%) está {4}",
                selected.Count,
                selected.Count == 1 ? "sessão" : "sessões",
                obsP95,
                obsFanPct,
                actionTxt);

            var notes = new List<string>();
            if (selected.Count < 3)
                notes.Add("Com 3+ gameplays pesadas a calibração fica ainda mais precisa.");
            if (rec.UsedShortSessionsFallback)
                notes.Add("Usando sessões curtas (< 3 min) porque ainda não há sessões longas.");
            if (rec.FanPctEstimated)
                notes.Add("Fan % estimado pela curva atual (sessões antigas sem fan_pwm_percent).");
            if (smoothed)
                notes.Add(string.Format(CultureInfo.InvariantCulture, "Rampa suavizada por oscilação térmica (±σ {0:0.0} °C).", obsStd));
            notes.Add("Modo somente sugestão: aplique manualmente os 5 pontos no AMD Adrenalin se concordar.");
            rec.Note = string.Join(" ", notes);

            return rec;
        }

        private static FanCurve BuildNoHistorySuggestion(FanCurve current, FanProfile profile)
        {
            var sug = current.Clone();
            int offset = profile == FanProfile.Frio ? 8 : (profile == FanProfile.Silencioso ? -6 : 0);
            int floor = Math.Max(20, Math.Min(30, current.Points[0].SpeedPct));

            sug.Points[0].SpeedPct = Clamp(current.Points[0].SpeedPct + (offset < 0 ? -3 : 0), floor, 35);
            sug.Points[1].SpeedPct = Clamp(current.Points[1].SpeedPct + offset / 2, floor + 5, 55);
            sug.Points[2].SpeedPct = Clamp(current.Points[2].SpeedPct + offset, floor + 10, 75);
            sug.Points[3].SpeedPct = Clamp(current.Points[3].SpeedPct + offset, floor + 15, 90);
            sug.Points[4].SpeedPct = Math.Max(95, current.Points[4].SpeedPct);

            EnforceValidAdrenalinCurve(sug, floor);
            return sug;
        }

        private static void EnforceValidAdrenalinCurve(FanCurve curve, int minSpeed)
        {
            // Garante temperaturas estritamente crescentes (mínimo +5 °C entre pontos)
            curve.Points[0].TempC = Clamp(curve.Points[0].TempC, 30, 55);
            for (int i = 1; i < 5; i++)
            {
                int minT = curve.Points[i - 1].TempC + 5;
                int maxT = 100 - (4 - i) * 5;
                curve.Points[i].TempC = Clamp(curve.Points[i].TempC, minT, maxT);
            }

            // Garante velocidades crescentes ou iguais, dentro de [minSpeed, 100]
            curve.Points[0].SpeedPct = Clamp(curve.Points[0].SpeedPct, minSpeed, 100);
            for (int i = 1; i < 5; i++)
            {
                curve.Points[i].SpeedPct = Clamp(curve.Points[i].SpeedPct, curve.Points[i - 1].SpeedPct, 100);
            }
        }
    }
}
