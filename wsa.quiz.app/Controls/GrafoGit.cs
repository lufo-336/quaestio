using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Wsa.Quiz.Core.Models.Laboratorio.Git;
using Wsa.Quiz.Core.Risorse;

namespace Wsa.Quiz.App.Controls;

/// <summary>
/// Disegna il grafo verticale dei commit di un <see cref="RepoSimulato"/>:
/// commit più recente in alto, colonne per branch in ordine di creazione (main a sinistra),
/// frecce dal figlio al genitore con punta sul genitore, pillole dei branch e badge HEAD distinto,
/// commit irraggiungibili sbiaditi con bordo tratteggiato.
/// Cresce in altezza senza ScrollViewer interno (lo scorrimento spetta alla pagina).
/// </summary>
public class GrafoGit : ContentControl
{
    public static readonly StyledProperty<RepoSimulato?> RepoProperty =
        AvaloniaProperty.Register<GrafoGit, RepoSimulato?>(nameof(Repo));

    public static readonly StyledProperty<bool> MostraIrraggiungibiliProperty =
        AvaloniaProperty.Register<GrafoGit, bool>(nameof(MostraIrraggiungibili), true);

    /// <summary>Repository simulato da rappresentare; impostarlo ridisegna il grafo.</summary>
    public RepoSimulato? Repo
    {
        get => GetValue(RepoProperty);
        set => SetValue(RepoProperty, value);
    }

    /// <summary>Se true, mostra i commit non raggiungibili da nessun branch né da HEAD.</summary>
    public bool MostraIrraggiungibili
    {
        get => GetValue(MostraIrraggiungibiliProperty);
        set => SetValue(MostraIrraggiungibiliProperty, value);
    }

    static GrafoGit()
    {
        RepoProperty.Changed.AddClassHandler<GrafoGit>((c, _) => c.Aggiorna());
        MostraIrraggiungibiliProperty.Changed.AddClassHandler<GrafoGit>((c, _) => c.Aggiorna());
    }

    private readonly Border _contenitoreEsterno;
    private readonly GrafoPanel _diagramma;
    private readonly FrecceLayer _frecceLayer;
    private readonly TextBlock _vuotoTesto;
    private readonly List<NodoVista> _nodiVista = new();

    // Palette risolta dal tema corrente e aggiornata su attach / cambio tema.
    private IBrush _brushSfondo = new SolidColorBrush(Color.Parse("#e8e7e3"));
    private IBrush _brushSfondoRialzato = new SolidColorBrush(Color.Parse("#f1f0ec"));
    private IBrush _brushTestoPrincipale = new SolidColorBrush(Color.Parse("#141413"));
    private IBrush _brushTestoAttenuato = new SolidColorBrush(Color.Parse("#57564f"));
    private IBrush _brushRigaForte = new SolidColorBrush(Color.Parse("#141413"));
    private IBrush _brushRigaDebole = new SolidColorBrush(Color.Parse("#d6d5d0"));
    private IBrush _brushAccento = new SolidColorBrush(Color.Parse("#3a6cb8"));
    private IBrush _brushAccentoTesto = Brushes.White;
    private FontFamily _fontCodice = FontFamily.Default;

    public GrafoGit()
    {
        MinWidth = 0;
        HorizontalAlignment = HorizontalAlignment.Stretch;
        VerticalAlignment = VerticalAlignment.Top;

        _frecceLayer = new FrecceLayer(this);
        _diagramma = new GrafoPanel(this, _frecceLayer);
        _vuotoTesto = new TextBlock
        {
            Text = Strings.Git_Grafo_NessunCommit,
            FontSize = AppEnv.TouchMode ? 13.0 : 12.5,
            FontStyle = FontStyle.Italic,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 18),
            TextWrapping = TextWrapping.Wrap
        };
        _contenitoreEsterno = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(0),
            Child = _vuotoTesto
        };
        Content = _contenitoreEsterno;

        QuizColors.CollegaCambioTema(this, AggiornaColoriTema);
        AggiornaColoriTema();
    }

    /// <summary>Ridisegna il grafo leggendo lo stato attuale di <see cref="Repo"/>.</summary>
    public void Aggiorna()
    {
        _nodiVista.Clear();
        _diagramma.Children.Clear();

        var repo = Repo;
        if (repo == null || repo.Commit.Count == 0)
        {
            MostraStatoVuoto();
            return;
        }

        // 1. Raggiungibili da qualsiasi branch o da HEAD.
        var raggiungibili = new HashSet<string>(StringComparer.Ordinal);
        foreach (string branch in repo.Branch.Keys)
        {
            foreach (string id in repo.Raggiungibili(branch))
                raggiungibili.Add(id);
        }
        if (repo.HeadCommit != null)
        {
            foreach (string id in repo.Raggiungibili(repo.HeadCommit))
                raggiungibili.Add(id);
        }

        // 2. Ordine delle righe: più recente in alto (inverso dell'ordine di creazione).
        bool mostraIrragg = MostraIrraggiungibili;
        var commitVisibili = new List<CommitSim>();
        foreach (var commit in repo.Commit.Values.Reverse())
        {
            if (mostraIrragg || raggiungibili.Contains(commit.Etichetta))
                commitVisibili.Add(commit);
        }

        if (commitVisibili.Count == 0)
        {
            MostraStatoVuoto();
            return;
        }

        // 3. Ordine dei branch: main sempre a sinistra, poi gli altri in ordine di creazione.
        var branchOrdinati = new List<string>(repo.Branch.Count);
        if (repo.Branch.ContainsKey("main"))
            branchOrdinati.Add("main");
        foreach (string nome in repo.Branch.Keys)
        {
            if (!string.Equals(nome, "main", StringComparison.Ordinal))
                branchOrdinati.Add(nome);
        }

        // 4. Assegnazione colonna logica a ogni commit visibile.
        var colonnaLogica = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int bIdx = 0; bIdx < branchOrdinati.Count; bIdx++)
        {
            string? cur = repo.Branch[branchOrdinati[bIdx]];
            var visitati = new HashSet<string>(StringComparer.Ordinal);
            while (cur != null && visitati.Add(cur) && repo.Commit.TryGetValue(cur, out var c))
            {
                if (!colonnaLogica.ContainsKey(cur))
                    colonnaLogica[cur] = bIdx;
                cur = c.Genitori.Count > 0 ? c.Genitori[0] : null;
            }
        }

        int colStaccati = branchOrdinati.Count;
        int colIrraggiungibili = branchOrdinati.Count + 1;
        foreach (var commit in commitVisibili)
        {
            if (colonnaLogica.ContainsKey(commit.Etichetta))
                continue;
            colonnaLogica[commit.Etichetta] = raggiungibili.Contains(commit.Etichetta)
                ? colStaccati
                : colIrraggiungibili;
        }

        // Compatta eventuali colonne vuote mantenendo l'ordine relativo (es. branch sulla stessa punta).
        var colonneUsate = colonnaLogica.Values.Distinct().OrderBy(x => x).ToList();
        var mappaColonne = new Dictionary<int, int>();
        for (int i = 0; i < colonneUsate.Count; i++)
            mappaColonne[colonneUsate[i]] = i;
        int numeroColonne = Math.Max(1, colonneUsate.Count);

        // 5. Branch puntati da ciascun commit.
        var branchPerCommit = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (string nomeBranch in branchOrdinati)
        {
            string target = repo.Branch[nomeBranch];
            if (!branchPerCommit.TryGetValue(target, out var lista))
            {
                lista = new List<string>();
                branchPerCommit[target] = lista;
            }
            lista.Add(nomeBranch);
        }

        // 6. Costruzione nodi visivi.
        _diagramma.Children.Add(_frecceLayer);

        var indiceRiga = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int r = 0; r < commitVisibili.Count; r++)
            indiceRiga[commitVisibili[r].Etichetta] = r;

        for (int r = 0; r < commitVisibili.Count; r++)
        {
            var commit = commitVisibili[r];
            bool irraggiungibile = !raggiungibili.Contains(commit.Etichetta);
            bool eHead = string.Equals(repo.HeadCommit, commit.Etichetta, StringComparison.Ordinal);
            branchPerCommit.TryGetValue(commit.Etichetta, out var branchesSuCommit);

            var vista = CreaNodoVista(
                commit,
                r,
                mappaColonne[colonnaLogica[commit.Etichetta]],
                irraggiungibile,
                eHead,
                repo.HeadStaccato,
                repo.HeadBranch,
                branchesSuCommit);

            _nodiVista.Add(vista);
            _diagramma.Children.Add(vista.Box);
            _diagramma.Children.Add(vista.MessaggioText);
            if (vista.PillolePanel != null)
                _diagramma.Children.Add(vista.PillolePanel);
        }

        // 7. Archi figlio -> genitore (solo tra commit visibili).
        var archi = new List<ArcoGrafo>();
        foreach (var commit in commitVisibili)
        {
            int rFiglio = indiceRiga[commit.Etichetta];
            int cFiglio = _nodiVista[rFiglio].Colonna;
            bool irragg = _nodiVista[rFiglio].Irraggiungibile;

            for (int g = 0; g < commit.Genitori.Count; g++)
            {
                string idGen = commit.Genitori[g];
                if (!indiceRiga.TryGetValue(idGen, out int rGen))
                    continue;
                int cGen = _nodiVista[rGen].Colonna;
                if (rGen <= rFiglio)
                    continue;

                archi.Add(new ArcoGrafo(rFiglio, cFiglio, rGen, cGen, g, irragg));
            }
        }

        _contenitoreEsterno.Child = _diagramma;
        _diagramma.ImpostaDati(_nodiVista, archi, numeroColonne);
        ApplicaColoriNodi();
        _diagramma.InvalidateMeasure();
        _frecceLayer.InvalidateVisual();
    }

    private void MostraStatoVuoto()
    {
        _vuotoTesto.Text = Strings.Git_Grafo_NessunCommit;
        _diagramma.ImpostaDati(Array.Empty<NodoVista>(), Array.Empty<ArcoGrafo>(), 0);
        _frecceLayer.AggiornaDati(Array.Empty<TracciaFreccia>(), Array.Empty<Rect>());
        _contenitoreEsterno.Child = _vuotoTesto;
    }

    private NodoVista CreaNodoVista(
        CommitSim commit,
        int riga,
        int colonna,
        bool irraggiungibile,
        bool eHead,
        bool headStaccato,
        string? headBranch,
        List<string>? branchesSuCommit)
    {
        bool touch = AppEnv.TouchMode;

        var etichettaText = new TextBlock
        {
            Text = commit.Etichetta,
            FontWeight = FontWeight.ExtraBold,
            FontSize = touch ? 10.5 : 11.0,
            FontFamily = _fontCodice,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxLines = 1
        };

        var box = new Border
        {
            Padding = new Thickness(4, 2),
            CornerRadius = new CornerRadius(0),
            BorderThickness = irraggiungibile ? new Thickness(0) : new Thickness(eHead ? 2.5 : 1.5),
            MinHeight = touch ? 26.0 : 24.0,
            Opacity = irraggiungibile ? 0.45 : 1.0,
            Child = etichettaText
        };

        var messaggioText = new TextBlock
        {
            Text = commit.Messaggio.Replace('\r', ' ').Replace('\n', ' '),
            FontSize = touch ? 11.5 : 12.0,
            TextWrapping = TextWrapping.NoWrap,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxLines = 1,
            VerticalAlignment = VerticalAlignment.Center,
            Opacity = irraggiungibile ? 0.45 : 1.0
        };

        var pillole = new List<PillolaInfo>();
        WrapPanel? pillolePanel = null;

        if ((branchesSuCommit != null && branchesSuCommit.Count > 0) ||
            (eHead && headStaccato) ||
            irraggiungibile)
        {
            pillolePanel = new WrapPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };

            if (eHead && headStaccato)
            {
                var headBadge = CreaPillola(
                    "HEAD",
                    TipoPillola.Head,
                    touch,
                    opacita: 1.0,
                    out var headTxt);
                pillole.Add(new PillolaInfo(headBadge, headTxt, TipoPillola.Head));
                pillolePanel.Children.Add(headBadge);
            }

            if (branchesSuCommit != null)
            {
                // Branch corrente prima (con HEAD subito accanto), poi gli altri in ordine di creazione.
                var ordinati = branchesSuCommit
                    .OrderByDescending(b => !headStaccato && string.Equals(b, headBranch, StringComparison.Ordinal))
                    .ToList();

                foreach (string b in ordinati)
                {
                    bool corrente = !headStaccato && string.Equals(b, headBranch, StringComparison.Ordinal);
                    var tipo = corrente ? TipoPillola.BranchCorrente : TipoPillola.Branch;
                    var badge = CreaPillola(b, tipo, touch, 1.0, out var txt);
                    pillole.Add(new PillolaInfo(badge, txt, tipo));
                    pillolePanel.Children.Add(badge);

                    if (corrente && eHead)
                    {
                        var headBadge = CreaPillola("HEAD", TipoPillola.Head, touch, 1.0, out var headTxt);
                        pillole.Add(new PillolaInfo(headBadge, headTxt, TipoPillola.Head));
                        pillolePanel.Children.Add(headBadge);
                    }
                }
            }

            if (irraggiungibile)
            {
                var irrBadge = CreaPillola(
                    Strings.Git_Grafo_Irraggiungibile,
                    TipoPillola.Irraggiungibile,
                    touch,
                    opacita: 0.55,
                    out var irrTxt);
                pillole.Add(new PillolaInfo(irrBadge, irrTxt, TipoPillola.Irraggiungibile));
                pillolePanel.Children.Add(irrBadge);
            }
        }

        return new NodoVista(
            commit.Etichetta,
            riga,
            colonna,
            irraggiungibile,
            eHead,
            box,
            etichettaText,
            messaggioText,
            pillolePanel,
            pillole);
    }

    private Border CreaPillola(string testo, TipoPillola tipo, bool touch, double opacita, out TextBlock textBlock)
    {
        bool eMonospazio = tipo != TipoPillola.Irraggiungibile;
        textBlock = new TextBlock
        {
            Text = testo,
            FontSize = touch ? 10.0 : 10.5,
            FontWeight = tipo == TipoPillola.Head ? FontWeight.ExtraBold : FontWeight.Bold,
            FontStyle = tipo == TipoPillola.Irraggiungibile ? FontStyle.Italic : FontStyle.Normal,
            FontFamily = eMonospazio ? _fontCodice : FontFamily,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxLines = 1
        };

        return new Border
        {
            Padding = new Thickness(5, 1),
            Margin = new Thickness(0, 1, 4, 1),
            CornerRadius = new CornerRadius(0),
            BorderThickness = tipo == TipoPillola.Branch || tipo == TipoPillola.Irraggiungibile
                ? new Thickness(1)
                : new Thickness(0),
            Opacity = opacita,
            Child = textBlock
        };
    }

    // ------------------------------------------------------------------ TEMA E COLORI

    private void AggiornaColoriTema()
    {
        _brushSfondo = RisorsaBrush("Sfondo", _brushSfondo);
        _brushSfondoRialzato = RisorsaBrush("SfondoRialzato", _brushSfondoRialzato);
        _brushTestoPrincipale = RisorsaBrush("TestoPrincipale", _brushTestoPrincipale);
        _brushTestoAttenuato = RisorsaBrush("TestoAttenuato", _brushTestoAttenuato);
        _brushRigaForte = RisorsaBrush("RigaForte", _brushRigaForte);
        _brushRigaDebole = RisorsaBrush("RigaDebole", _brushRigaDebole);
        _brushAccento = RisorsaBrush("AccentoBrush", _brushAccento);
        _brushAccentoTesto = RisorsaBrush("AccentoTestoBrush", _brushAccentoTesto);
        _fontCodice = RisorsaFont("FontCodice", _fontCodice);

        _contenitoreEsterno.Background = _brushSfondoRialzato;
        _contenitoreEsterno.BorderBrush = _brushRigaDebole;
        _vuotoTesto.Foreground = _brushTestoAttenuato;

        ApplicaColoriNodi();
        if (_nodiVista.Count > 0)
            _diagramma.InvalidateMeasure();
        _frecceLayer.InvalidateVisual();
    }

    private void ApplicaColoriNodi()
    {
        foreach (var nodo in _nodiVista)
        {
            nodo.EtichettaText.FontFamily = _fontCodice;

            if (nodo.Irraggiungibile)
            {
                nodo.Box.Background = _brushSfondo;
                nodo.Box.BorderBrush = _brushTestoAttenuato;
                nodo.EtichettaText.Foreground = _brushTestoAttenuato;
                nodo.MessaggioText.Foreground = _brushTestoAttenuato;
            }
            else if (nodo.EHead)
            {
                nodo.Box.Background = _brushSfondo;
                nodo.Box.BorderBrush = _brushAccento;
                nodo.EtichettaText.Foreground = _brushTestoPrincipale;
                nodo.MessaggioText.Foreground = _brushTestoPrincipale;
            }
            else
            {
                nodo.Box.Background = _brushSfondo;
                nodo.Box.BorderBrush = _brushRigaForte;
                nodo.EtichettaText.Foreground = _brushTestoPrincipale;
                nodo.MessaggioText.Foreground = _brushTestoPrincipale;
            }

            foreach (var p in nodo.Pillole)
            {
                if (p.Tipo != TipoPillola.Irraggiungibile)
                    p.Testo.FontFamily = _fontCodice;

                switch (p.Tipo)
                {
                    case TipoPillola.Head:
                        p.Bordo.Background = _brushAccento;
                        p.Bordo.BorderBrush = _brushAccento;
                        p.Testo.Foreground = _brushAccentoTesto;
                        break;

                    case TipoPillola.BranchCorrente:
                        p.Bordo.Background = _brushRigaForte;
                        p.Bordo.BorderBrush = _brushRigaForte;
                        p.Testo.Foreground = _brushSfondo;
                        break;

                    case TipoPillola.Branch:
                        p.Bordo.Background = _brushSfondo;
                        p.Bordo.BorderBrush = _brushRigaForte;
                        p.Testo.Foreground = _brushTestoPrincipale;
                        break;

                    case TipoPillola.Irraggiungibile:
                        p.Bordo.Background = _brushSfondo;
                        p.Bordo.BorderBrush = _brushTestoAttenuato;
                        p.Testo.Foreground = _brushTestoAttenuato;
                        break;
                }
            }
        }
    }

    private static IBrush RisorsaBrush(string chiave, IBrush fallback)
    {
        if (Application.Current != null &&
            Application.Current.TryFindResource(chiave, Application.Current.ActualThemeVariant, out var val) &&
            val is IBrush b)
        {
            return b;
        }
        return fallback;
    }

    private static FontFamily RisorsaFont(string chiave, FontFamily fallback)
    {
        if (Application.Current != null &&
            Application.Current.TryFindResource(chiave, Application.Current.ActualThemeVariant, out var val) &&
            val is FontFamily f)
        {
            return f;
        }
        return fallback;
    }

    // ------------------------------------------------------------------ LAYER FRECCE E BORDI TRATTEGGIATI

    private sealed class FrecceLayer : Control
    {
        private readonly GrafoGit _owner;
        private IReadOnlyList<TracciaFreccia> _tracce = Array.Empty<TracciaFreccia>();
        private IReadOnlyList<Rect> _bordiTratteggiati = Array.Empty<Rect>();

        public FrecceLayer(GrafoGit owner)
        {
            _owner = owner;
            IsHitTestVisible = false;
        }

        public void AggiornaDati(IReadOnlyList<TracciaFreccia> tracce, IReadOnlyList<Rect> bordiTratteggiati)
        {
            _tracce = tracce;
            _bordiTratteggiati = bordiTratteggiati;
            InvalidateVisual();
        }

        public override void Render(DrawingContext context)
        {
            var penNormale = new Pen(_owner._brushRigaForte, 1.5);
            var penTratteggiata = new Pen(_owner._brushTestoAttenuato, 1.25, DashStyle.Dash);
            var penBordoIrragg = new Pen(_owner._brushTestoAttenuato, 1.5, DashStyle.Dash);

            foreach (var traccia in _tracce)
            {
                if (traccia.Punti.Count < 2) continue;

                var brush = traccia.Irraggiungibile ? _owner._brushTestoAttenuato : _owner._brushRigaForte;
                var pen = traccia.Irraggiungibile ? penTratteggiata : penNormale;

                if (traccia.Irraggiungibile)
                {
                    using (context.PushOpacity(0.45))
                        DisegnaFreccia(context, traccia.Punti, brush, pen);
                }
                else
                {
                    DisegnaFreccia(context, traccia.Punti, brush, pen);
                }
            }

            if (_bordiTratteggiati.Count > 0)
            {
                using (context.PushOpacity(0.45))
                {
                    foreach (var rect in _bordiTratteggiati)
                    {
                        if (rect.Width > 2 && rect.Height > 2)
                            context.DrawRectangle(null, penBordoIrragg, rect.Deflate(0.75));
                    }
                }
            }
        }

        private static void DisegnaFreccia(
            DrawingContext context,
            IReadOnlyList<Point> punti,
            IBrush brush,
            Pen pen)
        {
            int n = punti.Count;
            for (int i = 0; i < n - 2; i++)
                context.DrawLine(pen, punti[i], punti[i + 1]);

            var pStart = punti[n - 2];
            var pTip = punti[n - 1];
            double dx = pTip.X - pStart.X;
            double dy = pTip.Y - pStart.Y;
            double len = Math.Sqrt(dx * dx + dy * dy);
            if (len < 1.0) return;

            double ux = dx / len;
            double uy = dy / len;
            const double arrowLen = 6.5;
            const double arrowHalfW = 3.5;

            double trim = Math.Min(len, arrowLen - 1.5);
            var pLineEnd = new Point(pTip.X - ux * trim, pTip.Y - uy * trim);
            context.DrawLine(pen, pStart, pLineEnd);

            var baseCenter = new Point(pTip.X - ux * arrowLen, pTip.Y - uy * arrowLen);
            double perpX = -uy * arrowHalfW;
            double perpY = ux * arrowHalfW;
            var left = new Point(baseCenter.X + perpX, baseCenter.Y + perpY);
            var right = new Point(baseCenter.X - perpX, baseCenter.Y - perpY);

            var geo = new StreamGeometry();
            using (var ctx = geo.Open())
            {
                ctx.BeginFigure(pTip, true);
                ctx.LineTo(left);
                ctx.LineTo(right);
                ctx.EndFigure(true);
            }
            context.DrawGeometry(brush, null, geo);
        }
    }

    // ------------------------------------------------------------------ PANEL DI LAYOUT VERTICALE

    private sealed class GrafoPanel : Panel
    {
        private readonly GrafoGit _owner;
        private readonly FrecceLayer _frecceLayer;
        private IReadOnlyList<NodoVista> _nodi = Array.Empty<NodoVista>();
        private IReadOnlyList<ArcoGrafo> _archi = Array.Empty<ArcoGrafo>();
        private int _numeroColonne;
        private LayoutCalcolato? _ultimoLayout;

        public GrafoPanel(GrafoGit owner, FrecceLayer frecceLayer)
        {
            _owner = owner;
            _frecceLayer = frecceLayer;
        }

        public void ImpostaDati(IReadOnlyList<NodoVista> nodi, IReadOnlyList<ArcoGrafo> archi, int numeroColonne)
        {
            _nodi = nodi;
            _archi = archi;
            _numeroColonne = numeroColonne;
            _ultimoLayout = null;
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            if (_nodi.Count == 0)
                return new Size(0, 0);

            double width = double.IsInfinity(availableSize.Width) || availableSize.Width <= 0
                ? 320.0
                : availableSize.Width;

            var layout = CalcolaLayout(width, misuraFigli: true);
            _ultimoLayout = layout;
            _frecceLayer.Measure(new Size(width, layout.TotalHeight));
            return new Size(width, layout.TotalHeight);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            if (_nodi.Count == 0)
            {
                _frecceLayer.AggiornaDati(Array.Empty<TracciaFreccia>(), Array.Empty<Rect>());
                return new Size(finalSize.Width, 0);
            }

            double width = finalSize.Width > 0 ? finalSize.Width : 320.0;
            var layout = _ultimoLayout != null && Math.Abs(_ultimoLayout.Width - width) < 0.5
                ? _ultimoLayout
                : CalcolaLayout(width, misuraFigli: true);

            _frecceLayer.Arrange(new Rect(0, 0, width, layout.TotalHeight));
            _frecceLayer.AggiornaDati(layout.Tracce, layout.BordiTratteggiati);

            for (int r = 0; r < _nodi.Count; r++)
            {
                var nodo = _nodi[r];
                var boxRect = layout.BoxRects[r];
                nodo.Box.Arrange(boxRect);

                var msgRect = layout.MessaggioRects[r];
                nodo.MessaggioText.Arrange(msgRect);

                if (nodo.PillolePanel != null && layout.PilloleRects[r].HasValue)
                    nodo.PillolePanel.Arrange(layout.PilloleRects[r]!.Value);
            }

            return new Size(width, layout.TotalHeight);
        }

        private LayoutCalcolato CalcolaLayout(double width, bool misuraFigli)
        {
            const double padX = 12.0;
            const double padY = 10.0;
            const double graphGap = 10.0;
            const double msgPillGap = 8.0;
            const double laneMinH = 14.0;
            const double lanePad = 10.0;
            const double trackSpacing = 5.0;

            int numCols = Math.Max(1, _numeroColonne);
            double usableW = Math.Max(60.0, width - 2.0 * padX);

            // Misura le etichette per dimensionare in modo compatto i riquadri senza sforare in larghezza.
            double maxLabelW = 30.0;
            if (misuraFigli)
            {
                foreach (var nodo in _nodi)
                {
                    nodo.Box.Measure(new Size(usableW, double.PositiveInfinity));
                    maxLabelW = Math.Max(maxLabelW, nodo.Box.DesiredSize.Width);
                }
            }

            double minInfoW = Math.Min(160.0, usableW * 0.48);
            double maxGraphW = Math.Max(48.0, usableW - graphGap - minInfoW);
            double idealNodeW = Math.Clamp(maxLabelW, 30.0, 44.0);
            double idealColStep = idealNodeW + 10.0;

            double colStep = numCols * idealColStep <= maxGraphW
                ? idealColStep
                : Math.Max(18.0, maxGraphW / numCols);
            double nodeW = Math.Clamp(idealNodeW, 14.0, Math.Max(14.0, colStep - 5.0));

            double graphW = numCols * colStep;
            double infoLeft = padX + graphW + graphGap;
            double infoW = Math.Max(30.0, width - padX - infoLeft);

            var colCenter = new double[numCols];
            for (int c = 0; c < numCols; c++)
                colCenter[c] = padX + c * colStep + colStep * 0.5;

            int numRows = _nodi.Count;
            var rowHeight = new double[numRows];
            var boxHeight = new double[numRows];
            var msgSizes = new Size[numRows];
            var pillSizes = new Size[numRows];

            for (int r = 0; r < numRows; r++)
            {
                var nodo = _nodi[r];
                if (misuraFigli)
                    nodo.Box.Measure(new Size(nodeW, double.PositiveInfinity));
                double bh = Math.Max(nodo.Box.DesiredSize.Height, AppEnv.TouchMode ? 26.0 : 24.0);
                boxHeight[r] = bh;

                Size pillSize = default;
                if (nodo.PillolePanel != null)
                {
                    double maxPillW = Math.Max(40.0, infoW * 0.65);
                    if (misuraFigli)
                        nodo.PillolePanel.Measure(new Size(maxPillW, double.PositiveInfinity));
                    pillSize = nodo.PillolePanel.DesiredSize;
                }
                pillSizes[r] = pillSize;

                double pillOcc = pillSize.Width > 0 ? pillSize.Width + msgPillGap : 0.0;
                double maxMsgW = Math.Max(24.0, infoW - pillOcc);
                if (misuraFigli)
                    nodo.MessaggioText.Measure(new Size(maxMsgW, double.PositiveInfinity));
                msgSizes[r] = nodo.MessaggioText.DesiredSize;

                double infoH = Math.Max(msgSizes[r].Height, pillSize.Height);
                rowHeight[r] = Math.Max(bh, infoH);
            }

            // Mappa di occupazione (riga, colonna) per evitare attraversamenti di riquadri nella stessa colonna.
            var occupato = new bool[numRows, numCols];
            for (int r = 0; r < numRows; r++)
                occupato[r, _nodi[r].Colonna] = true;

            bool ColonnaLibera(int c, int rDaEscluso, int rAEscluso)
            {
                for (int r = rDaEscluso + 1; r < rAEscluso; r++)
                {
                    if (occupato[r, c])
                        return false;
                }
                return true;
            }

            // 1. Calcola porte di uscita/ingresso e piano di instradamento per ogni arco figlio -> genitore.
            var uscitaPorte = new List<int>[numRows];
            var ingressoPorte = new List<int>[numRows];
            for (int r = 0; r < numRows; r++)
            {
                uscitaPorte[r] = new List<int>();
                ingressoPorte[r] = new List<int>();
            }
            for (int i = 0; i < _archi.Count; i++)
            {
                uscitaPorte[_archi[i].RigaFiglio].Add(i);
                ingressoPorte[_archi[i].RigaGenitore].Add(i);
            }

            var xStart = new double[_archi.Count];
            var xEnd = new double[_archi.Count];

            for (int r = 0; r < numRows; r++)
            {
                var uscite = uscitaPorte[r];
                uscite.Sort((a, b) =>
                {
                    int c = _archi[a].ColGenitore.CompareTo(_archi[b].ColGenitore);
                    return c != 0 ? c : _archi[a].IndiceGenitore.CompareTo(_archi[b].IndiceGenitore);
                });
                AssegnaPorte(uscite, _nodi[r].Colonna, colCenter, nodeW, xStart);

                var ingressi = ingressoPorte[r];
                ingressi.Sort((a, b) =>
                {
                    int c = _archi[a].ColFiglio.CompareTo(_archi[b].ColFiglio);
                    return c != 0 ? c : _archi[a].RigaFiglio.CompareTo(_archi[b].RigaFiglio);
                });
                AssegnaPorte(ingressi, _nodi[r].Colonna, colCenter, nodeW, xEnd);
            }

            // 2. Classifica ogni arco e raccoglie i segmenti nelle corsie inter-riga (0 .. numRows-2).
            var piani = new PianoArco[_archi.Count];
            var segmentiCorsia = new List<SegmentoCorsia>[Math.Max(1, numRows - 1)];
            for (int r = 0; r < segmentiCorsia.Length; r++)
                segmentiCorsia[r] = new List<SegmentoCorsia>();

            var bypassPerGutter = new Dictionary<int, List<int>>();

            for (int i = 0; i < _archi.Count; i++)
            {
                var arco = _archi[i];
                double xs = xStart[i];
                double xe = xEnd[i];
                var piano = new PianoArco(arco, xs, xe);
                piani[i] = piano;

                if (arco.ColFiglio == arco.ColGenitore)
                {
                    if (ColonnaLibera(arco.ColFiglio, arco.RigaFiglio, arco.RigaGenitore))
                    {
                        if (Math.Abs(xs - xe) < 0.8)
                        {
                            piano.Tipo = TipoPercorso.VerticaleDiretta;
                        }
                        else
                        {
                            piano.Tipo = TipoPercorso.PassoSingolaCorsia;
                            piano.Corsia1 = arco.RigaFiglio;
                            segmentiCorsia[piano.Corsia1].Add(new SegmentoCorsia(
                                piano, IsPrimo: true, Math.Min(xs, xe), Math.Max(xs, xe)));
                        }
                    }
                    else
                    {
                        piano.Tipo = TipoPercorso.ConGutter;
                        piano.Corsia1 = arco.RigaFiglio;
                        piano.Corsia2 = arco.RigaGenitore - 1;
                        piano.GutterIndex = arco.ColFiglio;
                        RegistraGutter(bypassPerGutter, piano.GutterIndex, i);
                    }
                }
                else
                {
                    if (ColonnaLibera(arco.ColGenitore, arco.RigaFiglio, arco.RigaGenitore))
                    {
                        piano.Tipo = TipoPercorso.PassoSingolaCorsia;
                        piano.Corsia1 = arco.RigaFiglio;
                        segmentiCorsia[piano.Corsia1].Add(new SegmentoCorsia(
                            piano, IsPrimo: true, Math.Min(xs, xe), Math.Max(xs, xe)));
                    }
                    else if (ColonnaLibera(arco.ColFiglio, arco.RigaFiglio, arco.RigaGenitore))
                    {
                        piano.Tipo = TipoPercorso.PassoSingolaCorsia;
                        piano.Corsia1 = arco.RigaGenitore - 1;
                        segmentiCorsia[piano.Corsia1].Add(new SegmentoCorsia(
                            piano, IsPrimo: true, Math.Min(xs, xe), Math.Max(xs, xe)));
                    }
                    else
                    {
                        piano.Tipo = TipoPercorso.ConGutter;
                        piano.Corsia1 = arco.RigaFiglio;
                        piano.Corsia2 = arco.RigaGenitore - 1;
                        piano.GutterIndex = arco.ColFiglio < arco.ColGenitore
                            ? arco.ColGenitore
                            : arco.ColFiglio;
                        RegistraGutter(bypassPerGutter, piano.GutterIndex, i);
                    }
                }
            }

            foreach (var kv in bypassPerGutter)
            {
                int gIdx = kv.Key;
                double baseGutterX = gIdx == 0
                    ? Math.Max(4.0, colCenter[0] - nodeW * 0.5 - 5.0)
                    : colCenter[gIdx] - colStep * 0.5;
                var lista = kv.Value;
                double stepGutter = Math.Min(3.5, 6.0 / Math.Max(1, lista.Count));
                double offStart = -0.5 * (lista.Count - 1) * stepGutter;

                for (int k = 0; k < lista.Count; k++)
                {
                    var p = piani[lista[k]];
                    p.GutterX = baseGutterX + offStart + k * stepGutter;
                    segmentiCorsia[p.Corsia1].Add(new SegmentoCorsia(
                        p, IsPrimo: true, Math.Min(p.StartX, p.GutterX), Math.Max(p.StartX, p.GutterX)));
                    segmentiCorsia[p.Corsia2].Add(new SegmentoCorsia(
                        p, IsPrimo: false, Math.Min(p.EndX, p.GutterX), Math.Max(p.EndX, p.GutterX)));
                }
            }

            // 3. Interval scheduling dei binari orizzontali nelle corsie inter-riga.
            var traccePerCorsia = new int[Math.Max(0, numRows - 1)];
            for (int r = 0; r < numRows - 1; r++)
                traccePerCorsia[r] = AssegnaBinari(segmentiCorsia[r]);

            // 4. Coordinate Y delle righe e delle corsie.
            var rowTop = new double[numRows];
            var laneTop = new double[Math.Max(0, numRows - 1)];
            double y = padY;

            for (int r = 0; r < numRows; r++)
            {
                rowTop[r] = y;
                y += rowHeight[r];

                if (r < numRows - 1)
                {
                    laneTop[r] = y;
                    int tracks = traccePerCorsia[r];
                    double lh = tracks > 0
                        ? Math.Max(laneMinH, 2.0 * lanePad + (tracks - 1) * trackSpacing)
                        : laneMinH;
                    y += lh;
                }
            }
            double totalHeight = y + padY;

            // 5. Rettangoli di riquadri, messaggi e pillole.
            var boxRects = new Rect[numRows];
            var msgRects = new Rect[numRows];
            var pillRects = new Rect?[numRows];
            var bordiTratteggiati = new List<Rect>();

            for (int r = 0; r < numRows; r++)
            {
                var nodo = _nodi[r];
                double bx = colCenter[nodo.Colonna] - nodeW * 0.5;
                double bh = boxHeight[r];
                double by = rowTop[r] + (rowHeight[r] - bh) * 0.5;
                var bRect = new Rect(bx, by, nodeW, bh);
                boxRects[r] = bRect;
                if (nodo.Irraggiungibile)
                    bordiTratteggiati.Add(bRect);

                var pSize = pillSizes[r];
                double pillOcc = pSize.Width > 0 ? pSize.Width + msgPillGap : 0.0;
                double availMsgW = Math.Max(0.0, infoW - pillOcc);
                double msgW = Math.Min(msgSizes[r].Width, availMsgW);
                double msgH = msgSizes[r].Height;
                double msgY = rowTop[r] + (rowHeight[r] - msgH) * 0.5;
                msgRects[r] = new Rect(infoLeft, msgY, msgW, msgH);

                if (nodo.PillolePanel != null && pSize.Width > 0)
                {
                    double px = infoLeft + (msgW > 0 ? msgW + msgPillGap : 0.0);
                    double pw = Math.Min(pSize.Width, Math.Max(0.0, infoLeft + infoW - px));
                    double ph = pSize.Height;
                    double py = rowTop[r] + (rowHeight[r] - ph) * 0.5;
                    pillRects[r] = new Rect(px, py, pw, ph);
                }
            }

            // 6. Polilinee finali delle frecce (dal figlio in alto al genitore in basso).
            double YBinario(int corsia, int binario) =>
                laneTop[corsia] + lanePad + binario * trackSpacing;

            var tracce = new List<TracciaFreccia>(piani.Length);
            foreach (var p in piani)
            {
                double yStart = boxRects[p.Arco.RigaFiglio].Bottom;
                double yEnd = boxRects[p.Arco.RigaGenitore].Top;
                var punti = new List<Point>(6);

                switch (p.Tipo)
                {
                    case TipoPercorso.VerticaleDiretta:
                        punti.Add(new Point(p.StartX, yStart));
                        punti.Add(new Point(p.EndX, yEnd));
                        break;

                    case TipoPercorso.PassoSingolaCorsia:
                    {
                        double ym = YBinario(p.Corsia1, p.Binario1);
                        punti.Add(new Point(p.StartX, yStart));
                        punti.Add(new Point(p.StartX, ym));
                        punti.Add(new Point(p.EndX, ym));
                        punti.Add(new Point(p.EndX, yEnd));
                        break;
                    }

                    case TipoPercorso.ConGutter:
                    {
                        double y1 = YBinario(p.Corsia1, p.Binario1);
                        double y2 = YBinario(p.Corsia2, p.Binario2);
                        punti.Add(new Point(p.StartX, yStart));
                        punti.Add(new Point(p.StartX, y1));
                        punti.Add(new Point(p.GutterX, y1));
                        punti.Add(new Point(p.GutterX, y2));
                        punti.Add(new Point(p.EndX, y2));
                        punti.Add(new Point(p.EndX, yEnd));
                        break;
                    }
                }

                tracce.Add(new TracciaFreccia(punti, p.Arco.Irraggiungibile));
            }

            return new LayoutCalcolato(width, totalHeight, boxRects, msgRects, pillRects, tracce, bordiTratteggiati);
        }

        private static void AssegnaPorte(
            List<int> indiciArchi,
            int colNodo,
            double[] colCenter,
            double nodeW,
            double[] destinazione)
        {
            int k = indiciArchi.Count;
            if (k == 0) return;

            double cx = colCenter[colNodo];
            if (k == 1)
            {
                destinazione[indiciArchi[0]] = cx;
                return;
            }

            double maxSpan = Math.Min(nodeW * 0.65, (k - 1) * 8.0);
            double x0 = cx - maxSpan * 0.5;
            double step = maxSpan / (k - 1);

            for (int i = 0; i < k; i++)
                destinazione[indiciArchi[i]] = x0 + i * step;
        }

        private static void RegistraGutter(Dictionary<int, List<int>> map, int gutterIdx, int arcoIdx)
        {
            if (!map.TryGetValue(gutterIdx, out var lista))
            {
                lista = new List<int>();
                map[gutterIdx] = lista;
            }
            lista.Add(arcoIdx);
        }

        private static int AssegnaBinari(List<SegmentoCorsia> segmenti)
        {
            if (segmenti.Count == 0) return 0;

            segmenti.Sort((a, b) =>
            {
                int c = a.XMin.CompareTo(b.XMin);
                return c != 0 ? c : a.XMax.CompareTo(b.XMax);
            });

            var binari = new List<List<(double Min, double Max)>>();
            const double margine = 6.0;

            foreach (var seg in segmenti)
            {
                int assegnato = -1;
                for (int b = 0; b < binari.Count; b++)
                {
                    bool libero = true;
                    foreach (var occ in binari[b])
                    {
                        if (Math.Max(seg.XMin, occ.Min) <= Math.Min(seg.XMax, occ.Max) + margine)
                        {
                            libero = false;
                            break;
                        }
                    }
                    if (libero)
                    {
                        assegnato = b;
                        break;
                    }
                }

                if (assegnato < 0)
                {
                    assegnato = binari.Count;
                    binari.Add(new List<(double, double)>());
                }

                binari[assegnato].Add((seg.XMin, seg.XMax));
                if (seg.IsPrimo)
                    seg.Piano.Binario1 = assegnato;
                else
                    seg.Piano.Binario2 = assegnato;
            }

            return binari.Count;
        }
    }

    // ------------------------------------------------------------------ TIPI INTERNI

    private enum TipoPillola
    {
        Head,
        BranchCorrente,
        Branch,
        Irraggiungibile
    }

    private sealed record PillolaInfo(Border Bordo, TextBlock Testo, TipoPillola Tipo);

    private sealed class NodoVista
    {
        public string Etichetta { get; }
        public int Riga { get; }
        public int Colonna { get; }
        public bool Irraggiungibile { get; }
        public bool EHead { get; }
        public Border Box { get; }
        public TextBlock EtichettaText { get; }
        public TextBlock MessaggioText { get; }
        public WrapPanel? PillolePanel { get; }
        public IReadOnlyList<PillolaInfo> Pillole { get; }

        public NodoVista(
            string etichetta,
            int riga,
            int colonna,
            bool irraggiungibile,
            bool eHead,
            Border box,
            TextBlock etichettaText,
            TextBlock messaggioText,
            WrapPanel? pillolePanel,
            IReadOnlyList<PillolaInfo> pillole)
        {
            Etichetta = etichetta;
            Riga = riga;
            Colonna = colonna;
            Irraggiungibile = irraggiungibile;
            EHead = eHead;
            Box = box;
            EtichettaText = etichettaText;
            MessaggioText = messaggioText;
            PillolePanel = pillolePanel;
            Pillole = pillole;
        }
    }

    private sealed record ArcoGrafo(
        int RigaFiglio,
        int ColFiglio,
        int RigaGenitore,
        int ColGenitore,
        int IndiceGenitore,
        bool Irraggiungibile);

    private enum TipoPercorso
    {
        VerticaleDiretta,
        PassoSingolaCorsia,
        ConGutter
    }

    private sealed class PianoArco
    {
        public ArcoGrafo Arco { get; }
        public double StartX { get; }
        public double EndX { get; }
        public TipoPercorso Tipo { get; set; }
        public int Corsia1 { get; set; }
        public int Corsia2 { get; set; }
        public int Binario1 { get; set; }
        public int Binario2 { get; set; }
        public int GutterIndex { get; set; }
        public double GutterX { get; set; }

        public PianoArco(ArcoGrafo arco, double startX, double endX)
        {
            Arco = arco;
            StartX = startX;
            EndX = endX;
        }
    }

    private sealed record SegmentoCorsia(PianoArco Piano, bool IsPrimo, double XMin, double XMax);

    private sealed record TracciaFreccia(IReadOnlyList<Point> Punti, bool Irraggiungibile);

    private sealed record LayoutCalcolato(
        double Width,
        double TotalHeight,
        Rect[] BoxRects,
        Rect[] MessaggioRects,
        Rect?[] PilloleRects,
        IReadOnlyList<TracciaFreccia> Tracce,
        IReadOnlyList<Rect> BordiTratteggiati);
}
