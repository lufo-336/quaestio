using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Wsa.Quiz.Core.Models.Laboratorio.Architettura;
using Wsa.Quiz.Core.Risorse;

namespace Wsa.Quiz.App.Controls;

/// <summary>
/// Stato visivo di un elemento (componente o collegamento) in <see cref="SchemaArchitettura"/>.
/// </summary>
public enum StatoElementoArch
{
    Normale,
    Selezionato,
    Segnato,
    Giusto,
    Sbagliato
}

/// <summary>
/// Disegna lo schema interattivo di una <see cref="VarianteArch"/> su una griglia a 3 colonne
/// con corsie orizzontali fra le righe (variante A del mockup): frecce ortogonali con punta
/// che non attraversano i riquadri, pillole-etichetta toccabili al centro delle frecce e
/// riquadri componente con nome, dettaglio e indicatore di istanze.
/// Cresce in altezza senza ScrollViewer interno (lo scorrimento verticale spetta alla pagina).
/// </summary>
public class SchemaArchitettura : ContentControl
{
    public static readonly StyledProperty<VarianteArch?> VarianteProperty =
        AvaloniaProperty.Register<SchemaArchitettura, VarianteArch?>(nameof(Variante));

    public static readonly StyledProperty<bool> InterattivoProperty =
        AvaloniaProperty.Register<SchemaArchitettura, bool>(nameof(Interattivo), true);

    /// <summary>Variante architetturale disegnata dal controllo; impostarla ricostruisce lo schema.</summary>
    public VarianteArch? Variante
    {
        get => GetValue(VarianteProperty);
        set => SetValue(VarianteProperty, value);
    }

    /// <summary>Se true, riquadri e pillole delle frecce rispondono al tocco emettendo <see cref="ElementoToccato"/>.</summary>
    public bool Interattivo
    {
        get => GetValue(InterattivoProperty);
        set => SetValue(InterattivoProperty, value);
    }

    /// <summary>Sollevato al tocco di un componente o di un collegamento (argomento = id dell'elemento).</summary>
    public event EventHandler<string>? ElementoToccato;

    static SchemaArchitettura()
    {
        VarianteProperty.Changed.AddClassHandler<SchemaArchitettura>((c, _) => c.Ricostruisci());
        InterattivoProperty.Changed.AddClassHandler<SchemaArchitettura>((c, _) => c.AggiornaInterattivita());
    }

    private readonly Dictionary<string, StatoElementoArch> _stati = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _numeriOrdine = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ComponenteVista> _componentiVista = new(StringComparer.Ordinal);
    private readonly Dictionary<string, PillolaVista> _pilloleVista = new(StringComparer.Ordinal);
    private readonly List<CollegamentoArch> _collegamenti = new();

    private readonly Border _contenitoreEsterno;
    private readonly DiagrammaPanel _diagramma;
    private readonly FrecceLayer _frecceLayer;

    // Palette risolta dal tema corrente e aggiornata su attach / cambio tema.
    private IBrush _brushSfondo = new SolidColorBrush(Color.Parse("#e8e7e3"));
    private IBrush _brushSfondoRialzato = new SolidColorBrush(Color.Parse("#f1f0ec"));
    private IBrush _brushTestoPrincipale = new SolidColorBrush(Color.Parse("#141413"));
    private IBrush _brushTestoAttenuato = new SolidColorBrush(Color.Parse("#57564f"));
    private IBrush _brushRigaForte = new SolidColorBrush(Color.Parse("#141413"));
    private IBrush _brushRigaDebole = new SolidColorBrush(Color.Parse("#d6d5d0"));
    private IBrush _brushAccento = new SolidColorBrush(Color.Parse("#3a6cb8"));
    private IBrush _brushAccentoTesto = Brushes.White;
    private IBrush _brushAccentoLink = new SolidColorBrush(Color.Parse("#3663a8"));
    private static readonly IBrush _brushNero = Brushes.Black;
    private static readonly IBrush _brushVerdeBordo = new SolidColorBrush(Color.Parse("#2B7168"));
    private static readonly IBrush _brushRossoBordo = new SolidColorBrush(Color.Parse("#8A252C"));
    private static readonly IBrush _brushTagSuEsito = new SolidColorBrush(Color.Parse("#E6FFFFFF"));
    private static readonly Cursor _manoCursor = new(StandardCursorType.Hand);

    public SchemaArchitettura()
    {
        MinWidth = 0;
        HorizontalAlignment = HorizontalAlignment.Stretch;

        _frecceLayer = new FrecceLayer(this);
        _diagramma = new DiagrammaPanel(this, _frecceLayer);
        _contenitoreEsterno = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(0),
            Child = _diagramma
        };
        Content = _contenitoreEsterno;

        QuizColors.CollegaCambioTema(this, AggiornaColoriTema);
        AggiornaColoriTema();
    }

    // ------------------------------------------------------------------ API PUBBLICA

    /// <summary>Imposta lo stato visivo di un componente o di una freccia identificati da <paramref name="id"/>.</summary>
    public void ImpostaStato(string id, StatoElementoArch stato)
    {
        if (string.IsNullOrWhiteSpace(id)) return;

        if (stato == StatoElementoArch.Normale)
            _stati.Remove(id);
        else
            _stati[id] = stato;

        ApplicaStatoSingolo(id);
        _frecceLayer.InvalidateVisual();
    }

    /// <summary>Riporta tutti i componenti e i collegamenti allo stato <see cref="StatoElementoArch.Normale"/>.</summary>
    public void AzzeraStati()
    {
        if (_stati.Count == 0) return;
        _stati.Clear();
        ApplicaStatiTutti();
        _frecceLayer.InvalidateVisual();
    }

    /// <summary>Mostra i numeri d'ordine (1, 2, …) sui riquadri dei componenti indicati.</summary>
    public void MostraNumeri(IReadOnlyList<string> idInOrdine)
    {
        _numeriOrdine.Clear();
        if (idInOrdine != null)
        {
            var perId = new Dictionary<string, List<int>>(StringComparer.Ordinal);
            for (int i = 0; i < idInOrdine.Count; i++)
            {
                string id = idInOrdine[i];
                if (string.IsNullOrWhiteSpace(id)) continue;
                if (!perId.TryGetValue(id, out var lista))
                {
                    lista = new List<int>();
                    perId[id] = lista;
                }
                lista.Add(i + 1);
            }

            foreach (var kv in perId)
                _numeriOrdine[kv.Key] = string.Join(", ", kv.Value);
        }

        AggiornaNumeriVisivi();
    }

    /// <summary>Nasconde tutti i numeri d'ordine sui riquadri.</summary>
    public void NascondiNumeri()
    {
        if (_numeriOrdine.Count == 0) return;
        _numeriOrdine.Clear();
        AggiornaNumeriVisivi();
    }

    // ------------------------------------------------------------------ COSTRUZIONE SCHEMA

    private void Ricostruisci()
    {
        _stati.Clear();
        _numeriOrdine.Clear();
        _componentiVista.Clear();
        _pilloleVista.Clear();
        _collegamenti.Clear();
        _diagramma.Children.Clear();

        var variante = Variante;
        var componenti = variante == null
            ? null
            : variante.Componenti
                .Where(c => c != null && !string.IsNullOrWhiteSpace(c.Id) && c.Riga >= 0)
                .ToList();
        if (variante == null || componenti == null || componenti.Count == 0)
        {
            _diagramma.ImpostaDati(Array.Empty<ComponenteArch>(), Array.Empty<CollegamentoArch>());
            _frecceLayer.AggiornaTracce(Array.Empty<TracciaFreccia>());
            _diagramma.InvalidateMeasure();
            return;
        }

        _diagramma.Children.Add(_frecceLayer);
        foreach (var comp in componenti)
        {
            var vista = CreaRiquadroComponente(comp);
            _componentiVista[comp.Id] = vista;
            _diagramma.Children.Add(vista.Root);
        }

        var compIds = new HashSet<string>(componenti.Select(c => c.Id), StringComparer.Ordinal);
        foreach (var link in variante.Collegamenti)
        {
            if (link == null || string.IsNullOrWhiteSpace(link.Id) || !compIds.Contains(link.Da) || !compIds.Contains(link.A))
                continue;
            _collegamenti.Add(link);
            var pillola = CreaPillolaCollegamento(link);
            _pilloleVista[link.Id] = pillola;
            _diagramma.Children.Add(pillola.HitTarget);
        }

        _diagramma.ImpostaDati(componenti, _collegamenti);
        AggiornaInterattivita();
        ApplicaStatiTutti();
        AggiornaNumeriVisivi();
        _diagramma.InvalidateMeasure();
    }

    private ComponenteVista CreaRiquadroComponente(ComponenteArch comp)
    {
        bool touch = AppEnv.TouchMode;

        var nomeText = new TextBlock
        {
            Text = comp.Nome,
            FontWeight = FontWeight.Bold,
            FontSize = touch ? 11.0 : 12.0,
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            MaxLines = 2,
            TextTrimming = TextTrimming.CharacterEllipsis
        };

        TextBlock? dettaglioText = null;
        if (!string.IsNullOrWhiteSpace(comp.Dettaglio))
        {
            dettaglioText = new TextBlock
            {
                Text = comp.Dettaglio,
                FontSize = touch ? 9.5 : 10.5,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                MaxLines = 2,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 2, 0, 0)
            };
        }

        Border? istanzeBadge = null;
        TextBlock? istanzeText = null;
        bool mostraIstanze = !string.Equals(comp.Ruolo, RuoliArch.Client, StringComparison.OrdinalIgnoreCase);
        bool singolaIstanza = comp.Istanze <= 1;
        if (mostraIstanze)
        {
            istanzeText = new TextBlock
            {
                Text = singolaIstanza ? Strings.Lab_Arch_UnNodo : $"\u00D7{comp.Istanze}",
                FontSize = touch ? 9.0 : 10.0,
                FontWeight = FontWeight.Bold
            };
            istanzeBadge = new Border
            {
                Padding = new Thickness(5, 1),
                Margin = new Thickness(0, 4, 0, 0),
                CornerRadius = new CornerRadius(0),
                BorderThickness = singolaIstanza ? new Thickness(1) : new Thickness(0),
                HorizontalAlignment = HorizontalAlignment.Center,
                Child = istanzeText
            };
        }

        var stack = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Center
        };
        stack.Children.Add(nomeText);
        if (dettaglioText != null) stack.Children.Add(dettaglioText);
        // Riga in basso: indicatore istanze e, se il componente e' raggiungibile da internet,
        // l'etichetta "pubblico" (serve a giudicare il difetto InternoEsposto).
        var rigaBadge = new WrapPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        if (istanzeBadge != null)
        {
            istanzeBadge.Margin = new Thickness(2, 4, 2, 0);
            rigaBadge.Children.Add(istanzeBadge);
        }
        Border? pubblicoBadge = null;
        TextBlock? pubblicoText = null;
        if (comp.Esposto)
        {
            pubblicoText = new TextBlock
            {
                Text = Strings.Lab_Arch_Pubblico,
                FontSize = touch ? 9.0 : 10.0,
                FontWeight = FontWeight.Bold
            };
            pubblicoBadge = new Border
            {
                Padding = new Thickness(5, 1),
                Margin = new Thickness(2, 4, 2, 0),
                CornerRadius = new CornerRadius(0),
                BorderThickness = new Thickness(1),
                Child = pubblicoText
            };
            rigaBadge.Children.Add(pubblicoBadge);
        }
        stack.Children.Add(rigaBadge);

        var numeroText = new TextBlock
        {
            FontSize = touch ? 9.5 : 10.5,
            FontWeight = FontWeight.Bold
        };
        var numeroBadge = new Border
        {
            Padding = new Thickness(4, 1),
            Margin = new Thickness(2, 4, 2, 0),
            CornerRadius = new CornerRadius(0),
            IsHitTestVisible = false,
            IsVisible = false,
            Child = numeroText
        };

        var griglia = new Grid();
        // Il numero d'ordine sta nella riga dei badge (prima dell'indicatore istanze): sopra il riquadro coprirebbe il nome.
        rigaBadge.Children.Insert(0, numeroBadge);
        griglia.Children.Add(stack);

        var root = new Border
        {
            Padding = new Thickness(5, 5),
            CornerRadius = new CornerRadius(0),
            MinHeight = Math.Max(LeggiSzTapMin(), 58.0),
            Child = griglia
        };

        var vista = new ComponenteVista(comp.Id, root, nomeText, dettaglioText, istanzeBadge, istanzeText, singolaIstanza, numeroBadge, numeroText);
        vista.PubblicoBadge = pubblicoBadge;
        vista.PubblicoText = pubblicoText;
        CollegaInterazione(root, comp.Id, hover =>
        {
            vista.InHover = hover;
            ApplicaStatoComponente(vista);
        });
        return vista;
    }

    private PillolaVista CreaPillolaCollegamento(CollegamentoArch link)
    {
        bool touch = AppEnv.TouchMode;
        double tapMin = LeggiSzTapMin();

        var testo = new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(link.Etichetta) ? link.Operazione : link.Etichetta,
            FontSize = touch ? 9.5 : 10.5,
            FontWeight = FontWeight.SemiBold,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.NoWrap,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxWidth = touch ? 110 : 140
        };

        var pillola = new Border
        {
            Padding = new Thickness(6, 3),
            CornerRadius = new CornerRadius(0),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Child = testo
        };

        // Contenitore trasparente con area minima >= SzTapMin per facilitare il tocco su telefono.
        var hitTarget = new Border
        {
            Background = Brushes.Transparent,
            MinWidth = tapMin,
            MinHeight = tapMin,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Child = pillola
        };

        var vista = new PillolaVista(link.Id, hitTarget, pillola, testo);
        CollegaInterazione(hitTarget, link.Id, hover =>
        {
            vista.InHover = hover;
            ApplicaStatoPillola(vista);
        });
        return vista;
    }

    private void CollegaInterazione(Border target, string elementoId, Action<bool> onHoverChanged)
    {
        target.Tapped += (_, e) =>
        {
            if (!Interattivo) return;
            e.Handled = true;
            ElementoToccato?.Invoke(this, elementoId);
        };
        target.KeyDown += (_, e) =>
        {
            if (!Interattivo) return;
            if (e.Key == Key.Enter || e.Key == Key.Space)
            {
                e.Handled = true;
                ElementoToccato?.Invoke(this, elementoId);
            }
        };
        target.PointerEntered += (_, _) =>
        {
            if (!Interattivo) return;
            onHoverChanged(true);
        };
        target.PointerExited += (_, _) => onHoverChanged(false);
    }

    // ------------------------------------------------------------------ STATI, INTERATTIVITA', NUMERI

    private StatoElementoArch StatoDi(string id) =>
        _stati.TryGetValue(id, out var stato) ? stato : StatoElementoArch.Normale;

    private void AggiornaInterattivita()
    {
        bool attivo = Interattivo;
        foreach (var v in _componentiVista.Values)
        {
            v.Root.IsHitTestVisible = attivo;
            v.Root.Focusable = attivo;
            v.Root.Cursor = attivo ? _manoCursor : null;
            if (!attivo) v.InHover = false;
        }
        foreach (var p in _pilloleVista.Values)
        {
            p.HitTarget.IsHitTestVisible = attivo;
            p.HitTarget.Focusable = attivo;
            p.HitTarget.Cursor = attivo ? _manoCursor : null;
            if (!attivo) p.InHover = false;
        }
        ApplicaStatiTutti();
    }

    private void AggiornaNumeriVisivi()
    {
        foreach (var v in _componentiVista.Values)
        {
            if (_numeriOrdine.TryGetValue(v.Id, out var testo) && !string.IsNullOrEmpty(testo))
            {
                v.NumeroText.Text = testo;
                v.NumeroBadge.IsVisible = true;
            }
            else
            {
                v.NumeroText.Text = string.Empty;
                v.NumeroBadge.IsVisible = false;
            }
        }
    }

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
        _brushAccentoLink = RisorsaBrush("AccentoLinkBrush", _brushAccentoLink);

        _contenitoreEsterno.Background = _brushSfondoRialzato;
        _contenitoreEsterno.BorderBrush = _brushRigaDebole;

        ApplicaStatiTutti();
        _frecceLayer.InvalidateVisual();
    }

    private void ApplicaStatiTutti()
    {
        foreach (var v in _componentiVista.Values)
            ApplicaStatoComponente(v);
        foreach (var p in _pilloleVista.Values)
            ApplicaStatoPillola(p);
    }

    private void ApplicaStatoSingolo(string id)
    {
        if (_componentiVista.TryGetValue(id, out var comp))
            ApplicaStatoComponente(comp);
        if (_pilloleVista.TryGetValue(id, out var pill))
            ApplicaStatoPillola(pill);
    }

    private void ApplicaStatoComponente(ComponenteVista v)
    {
        var stato = StatoDi(v.Id);
        v.NumeroBadge.Background = _brushAccento;
        v.NumeroText.Foreground = _brushAccentoTesto;

        switch (stato)
        {
            case StatoElementoArch.Selezionato:
                v.Root.Background = _brushAccento;
                v.Root.BorderBrush = _brushAccento;
                v.Root.BorderThickness = new Thickness(2);
                v.NomeText.Foreground = _brushAccentoTesto;
                if (v.DettaglioText != null) v.DettaglioText.Foreground = _brushAccentoTesto;
                if (v.IstanzeBadge != null && v.IstanzeText != null)
                {
                    v.IstanzeBadge.Background = _brushSfondoRialzato;
                    v.IstanzeBadge.BorderBrush = _brushTestoPrincipale;
                    v.IstanzeText.Foreground = _brushTestoPrincipale;
                }
                StilePubblico(v, _brushSfondoRialzato, _brushTestoPrincipale, _brushTestoPrincipale);
                break;

            case StatoElementoArch.Segnato:
                v.Root.Background = v.InHover ? _brushSfondoRialzato : _brushSfondo;
                v.Root.BorderBrush = _brushAccento;
                v.Root.BorderThickness = new Thickness(3);
                v.NomeText.Foreground = _brushTestoPrincipale;
                if (v.DettaglioText != null) v.DettaglioText.Foreground = _brushTestoAttenuato;
                ApplicaIstanzeNormali(v);
                break;

            case StatoElementoArch.Giusto:
                v.Root.Background = QuizColors.VerdeBrush;
                v.Root.BorderBrush = _brushVerdeBordo;
                v.Root.BorderThickness = new Thickness(2);
                v.NomeText.Foreground = _brushNero;
                if (v.DettaglioText != null) v.DettaglioText.Foreground = _brushNero;
                if (v.IstanzeBadge != null && v.IstanzeText != null)
                {
                    v.IstanzeBadge.Background = _brushTagSuEsito;
                    v.IstanzeBadge.BorderBrush = _brushVerdeBordo;
                    v.IstanzeText.Foreground = _brushNero;
                }
                StilePubblico(v, _brushTagSuEsito, _brushVerdeBordo, _brushNero);
                break;

            case StatoElementoArch.Sbagliato:
                v.Root.Background = QuizColors.RossoBrush;
                v.Root.BorderBrush = _brushRossoBordo;
                v.Root.BorderThickness = new Thickness(2);
                v.NomeText.Foreground = _brushNero;
                if (v.DettaglioText != null) v.DettaglioText.Foreground = _brushNero;
                if (v.IstanzeBadge != null && v.IstanzeText != null)
                {
                    v.IstanzeBadge.Background = _brushTagSuEsito;
                    v.IstanzeBadge.BorderBrush = _brushRossoBordo;
                    v.IstanzeText.Foreground = _brushNero;
                }
                StilePubblico(v, _brushTagSuEsito, _brushRossoBordo, _brushNero);
                break;

            default:
                v.Root.Background = v.InHover ? _brushSfondoRialzato : _brushSfondo;
                v.Root.BorderBrush = v.InHover ? _brushAccento : _brushRigaForte;
                v.Root.BorderThickness = new Thickness(1.5);
                v.NomeText.Foreground = _brushTestoPrincipale;
                if (v.DettaglioText != null) v.DettaglioText.Foreground = _brushTestoAttenuato;
                ApplicaIstanzeNormali(v);
                break;
        }
    }

    private static void StilePubblico(ComponenteVista v, IBrush sfondo, IBrush bordo, IBrush testo)
    {
        if (v.PubblicoBadge == null || v.PubblicoText == null) return;
        v.PubblicoBadge.Background = sfondo;
        v.PubblicoBadge.BorderBrush = bordo;
        v.PubblicoText.Foreground = testo;
    }

    private void ApplicaIstanzeNormali(ComponenteVista v)
    {
        StilePubblico(v, _brushSfondoRialzato, _brushTestoAttenuato, _brushTestoPrincipale);
        if (v.IstanzeBadge == null || v.IstanzeText == null) return;
        v.IstanzeBadge.Background = _brushSfondoRialzato;
        v.IstanzeBadge.BorderBrush = v.SingolaIstanza ? _brushTestoAttenuato : Brushes.Transparent;
        v.IstanzeText.Foreground = _brushTestoPrincipale;
    }

    private void ApplicaStatoPillola(PillolaVista p)
    {
        var stato = StatoDi(p.Id);
        switch (stato)
        {
            case StatoElementoArch.Selezionato:
                p.Pillola.Background = _brushAccento;
                p.Pillola.BorderBrush = _brushAccento;
                p.Pillola.BorderThickness = new Thickness(2);
                p.Testo.Foreground = _brushAccentoTesto;
                p.Testo.FontWeight = FontWeight.Bold;
                break;

            case StatoElementoArch.Segnato:
                p.Pillola.Background = p.InHover ? _brushSfondoRialzato : _brushSfondo;
                p.Pillola.BorderBrush = _brushAccento;
                p.Pillola.BorderThickness = new Thickness(2.5);
                p.Testo.Foreground = _brushAccentoLink;
                p.Testo.FontWeight = FontWeight.Bold;
                break;

            case StatoElementoArch.Giusto:
                p.Pillola.Background = QuizColors.VerdeBrush;
                p.Pillola.BorderBrush = _brushVerdeBordo;
                p.Pillola.BorderThickness = new Thickness(2);
                p.Testo.Foreground = _brushNero;
                p.Testo.FontWeight = FontWeight.Bold;
                break;

            case StatoElementoArch.Sbagliato:
                p.Pillola.Background = QuizColors.RossoBrush;
                p.Pillola.BorderBrush = _brushRossoBordo;
                p.Pillola.BorderThickness = new Thickness(2);
                p.Testo.Foreground = _brushNero;
                p.Testo.FontWeight = FontWeight.Bold;
                break;

            default:
                p.Pillola.Background = p.InHover ? _brushSfondoRialzato : _brushSfondo;
                p.Pillola.BorderBrush = p.InHover ? _brushAccento : _brushRigaForte;
                p.Pillola.BorderThickness = new Thickness(1.5);
                p.Testo.Foreground = _brushTestoPrincipale;
                p.Testo.FontWeight = FontWeight.SemiBold;
                break;
        }
    }

    private (IBrush Brush, double Spessore) StileFreccia(string id) => StatoDi(id) switch
    {
        StatoElementoArch.Selezionato => (_brushAccento, 2.5),
        StatoElementoArch.Segnato => (_brushAccento, 2.5),
        StatoElementoArch.Giusto => (QuizColors.VerdeBrush, 2.5),
        StatoElementoArch.Sbagliato => (QuizColors.RossoBrush, 2.5),
        _ => (_brushRigaForte, 1.5)
    };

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

    private static double LeggiSzTapMin()
    {
        if (Application.Current != null &&
            Application.Current.TryFindResource("SzTapMin", Application.Current.ActualThemeVariant, out var val) &&
            val is double d && d > 0)
        {
            return d;
        }
        return AppEnv.TouchMode ? 44.0 : 32.0;
    }

    // ------------------------------------------------------------------ LAYER FRECCE

    private sealed class FrecceLayer : Control
    {
        private readonly SchemaArchitettura _owner;
        private IReadOnlyList<TracciaFreccia> _tracce = Array.Empty<TracciaFreccia>();

        public FrecceLayer(SchemaArchitettura owner)
        {
            _owner = owner;
            IsHitTestVisible = false;
        }

        public void AggiornaTracce(IReadOnlyList<TracciaFreccia> tracce)
        {
            _tracce = tracce;
            InvalidateVisual();
        }

        public override void Render(DrawingContext context)
        {
            foreach (var traccia in _tracce)
            {
                if (traccia.Punti.Count < 2) continue;

                var (brush, spessore) = _owner.StileFreccia(traccia.Id);
                var pen = new Pen(brush, spessore);

                int n = traccia.Punti.Count;
                for (int i = 0; i < n - 2; i++)
                    context.DrawLine(pen, traccia.Punti[i], traccia.Punti[i + 1]);

                var pStart = traccia.Punti[n - 2];
                var pTip = traccia.Punti[n - 1];
                double dx = pTip.X - pStart.X;
                double dy = pTip.Y - pStart.Y;
                double len = Math.Sqrt(dx * dx + dy * dy);
                if (len < 1.0) continue;

                double ux = dx / len;
                double uy = dy / len;
                const double arrowLen = 8.0;
                const double arrowHalfW = 4.5;

                // La linea si ferma prima della punta per evitare che sporga dal triangolo.
                double trim = Math.Min(len, arrowLen - 2.0);
                var pLineEnd = new Point(pTip.X - ux * trim, pTip.Y - uy * trim);
                context.DrawLine(pen, pStart, pLineEnd);

                var baseCenter = new Point(pTip.X - ux * arrowLen, pTip.Y - uy * arrowLen);
                var perpX = -uy * arrowHalfW;
                var perpY = ux * arrowHalfW;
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
    }

    // ------------------------------------------------------------------ PANEL E INSTRADAMENTO ORTOGONALE (VARIANTE A)

    private sealed class DiagrammaPanel : Panel
    {
        private readonly SchemaArchitettura _owner;
        private readonly FrecceLayer _frecceLayer;
        private IReadOnlyList<ComponenteArch> _componenti = Array.Empty<ComponenteArch>();
        private IReadOnlyList<CollegamentoArch> _collegamenti = Array.Empty<CollegamentoArch>();

        private LayoutCalcolato? _ultimoLayout;

        public DiagrammaPanel(SchemaArchitettura owner, FrecceLayer frecceLayer)
        {
            _owner = owner;
            _frecceLayer = frecceLayer;
        }

        public void ImpostaDati(IReadOnlyList<ComponenteArch> componenti, IReadOnlyList<CollegamentoArch> collegamenti)
        {
            _componenti = componenti;
            _collegamenti = collegamenti;
            _ultimoLayout = null;
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            if (_componenti.Count == 0)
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
            if (_componenti.Count == 0)
            {
                _frecceLayer.AggiornaTracce(Array.Empty<TracciaFreccia>());
                return new Size(finalSize.Width, 0);
            }

            double width = finalSize.Width > 0 ? finalSize.Width : 320.0;
            var layout = _ultimoLayout != null && Math.Abs(_ultimoLayout.Width - width) < 0.5
                ? _ultimoLayout
                : CalcolaLayout(width, misuraFigli: true);

            _frecceLayer.Arrange(new Rect(0, 0, width, layout.TotalHeight));
            _frecceLayer.AggiornaTracce(layout.Tracce);

            foreach (var comp in _componenti)
            {
                if (!_owner._componentiVista.TryGetValue(comp.Id, out var vista)) continue;
                int col = Math.Clamp(comp.Colonna, 0, 2);
                double x = layout.ColLeft[col];
                double y = layout.RowTop[comp.Riga];
                double h = layout.RowHeight[comp.Riga];
                vista.Root.Arrange(new Rect(x, y, layout.BoxWidth, h));
            }

            foreach (var traccia in layout.Tracce)
            {
                if (!_owner._pilloleVista.TryGetValue(traccia.Id, out var pillola)) continue;
                var size = pillola.HitTarget.DesiredSize;
                double pw = size.Width;
                double ph = size.Height;
                double px = Math.Clamp(traccia.CentroPillola.X - pw / 2.0, 2.0, Math.Max(2.0, width - pw - 2.0));
                double py = Math.Clamp(traccia.CentroPillola.Y - ph / 2.0, 2.0, Math.Max(2.0, layout.TotalHeight - ph - 2.0));
                pillola.HitTarget.Arrange(new Rect(px, py, pw, ph));
            }

            return new Size(width, layout.TotalHeight);
        }

        private LayoutCalcolato CalcolaLayout(double width, bool misuraFigli)
        {
            const double padYTop = 10.0;
            const double padYBottom = 10.0;
            const double lanePad = 26.0;
            const double trackSpacing = 32.0;

            double padX = Math.Clamp(width * 0.04, 12.0, 20.0);
            double colGap = Math.Clamp(width * 0.04, 12.0, 24.0);
            double boxWidth = Math.Max(20.0, (width - 2.0 * padX - 2.0 * colGap) / 3.0);

            double[] colLeft =
            {
                padX,
                padX + boxWidth + colGap,
                padX + 2.0 * (boxWidth + colGap)
            };
            double[] gutterCenter =
            {
                padX * 0.5,
                colLeft[0] + boxWidth + colGap * 0.5,
                colLeft[1] + boxWidth + colGap * 0.5,
                colLeft[2] + boxWidth + padX * 0.5
            };

            int maxRiga = _componenti.Max(c => c.Riga);
            var rowHeight = new double[maxRiga + 1];
            double minBoxH = Math.Max(LeggiSzTapMin(), 58.0);

            var compPerId = new Dictionary<string, ComponenteArch>(StringComparer.Ordinal);
            var cellaOccupata = new HashSet<(int Riga, int Colonna)>();

            foreach (var comp in _componenti)
            {
                compPerId[comp.Id] = comp;
                cellaOccupata.Add((comp.Riga, Math.Clamp(comp.Colonna, 0, 2)));

                if (misuraFigli && _owner._componentiVista.TryGetValue(comp.Id, out var vista))
                {
                    vista.Root.Measure(new Size(boxWidth, double.PositiveInfinity));
                    rowHeight[comp.Riga] = Math.Max(rowHeight[comp.Riga], Math.Max(minBoxH, vista.Root.DesiredSize.Height));
                }
                else
                {
                    rowHeight[comp.Riga] = Math.Max(rowHeight[comp.Riga], minBoxH);
                }
            }

            if (misuraFigli)
            {
                foreach (var pill in _owner._pilloleVista.Values)
                    pill.HitTarget.Measure(new Size(width, double.PositiveInfinity));
            }

            // 1. Classificazione dei collegamenti e distribuzione delle porte top/bottom sui riquadri.
            var piani = new List<PianoFreccia>(_collegamenti.Count);
            var porteBottom = new Dictionary<string, List<PortaRichiesta>>(StringComparer.Ordinal);
            var porteTop = new Dictionary<string, List<PortaRichiesta>>(StringComparer.Ordinal);

            foreach (var link in _collegamenti)
            {
                if (!compPerId.TryGetValue(link.Da, out var da) || !compPerId.TryGetValue(link.A, out var a))
                    continue;
                if (ReferenceEquals(da, a) || string.Equals(da.Id, a.Id, StringComparison.Ordinal))
                    continue;

                int cA = Math.Clamp(da.Colonna, 0, 2);
                int cB = Math.Clamp(a.Colonna, 0, 2);
                int rA = da.Riga;
                int rB = a.Riga;

                bool exitBottom = rB >= rA;
                bool enterTop = rB > rA;

                var piano = new PianoFreccia(link, da, a, rA, cA, rB, cB, exitBottom, enterTop);
                piani.Add(piano);

                double targetX = colLeft[cB] + boxWidth * 0.5;
                double sourceX = colLeft[cA] + boxWidth * 0.5;

                var listaOut = exitBottom ? porteBottom : porteTop;
                if (!listaOut.TryGetValue(da.Id, out var outList))
                {
                    outList = new List<PortaRichiesta>();
                    listaOut[da.Id] = outList;
                }
                outList.Add(new PortaRichiesta(piano, IsStart: true, SortKey: targetX, SecondaryKey: rB));

                var listaIn = enterTop ? porteTop : porteBottom;
                if (!listaIn.TryGetValue(a.Id, out var inList))
                {
                    inList = new List<PortaRichiesta>();
                    listaIn[a.Id] = inList;
                }
                inList.Add(new PortaRichiesta(piano, IsStart: false, SortKey: sourceX, SecondaryKey: rA));
            }

            AssegnaCoordinatePorte(porteBottom, compPerId, colLeft, boxWidth);
            AssegnaCoordinatePorte(porteTop, compPerId, colLeft, boxWidth);

            // 2. Allocazione dei segmenti nelle corsie orizzontali (0..maxRiga) e nei corridoi verticali (0..3).
            var segmentiCorsia = new List<SegmentoCorsia>[maxRiga + 1];
            for (int r = 0; r <= maxRiga; r++)
                segmentiCorsia[r] = new List<SegmentoCorsia>();
            var corsiaHaVerticale = new bool[maxRiga + 1];
            var corsiaGutter = new List<PianoFreccia>[4];
            for (int g = 0; g < 4; g++)
                corsiaGutter[g] = new List<PianoFreccia>();

            foreach (var p in piani)
            {
                int dr = Math.Abs(p.RigaB - p.RigaA);
                if (p.RigaA == p.RigaB)
                {
                    // Stessa riga: arco a "U" nella corsia sotto la riga corrente.
                    p.Tipo = TipoPercorsoFreccia.OrizzontaleSingolaCorsia;
                    p.Corsia1 = p.RigaA;
                    segmentiCorsia[p.Corsia1].Add(new SegmentoCorsia(
                        p, IsPrimo: true,
                        Math.Min(p.StartX, p.EndX), Math.Max(p.StartX, p.EndX),
                        PrioritaSameRow: true));
                }
                else if (dr == 1 && p.ColA == p.ColB)
                {
                    int corsia = Math.Min(p.RigaA, p.RigaB);
                    corsiaHaVerticale[corsia] = true;

                    if (Math.Abs(p.StartX - p.EndX) < 1.5)
                    {
                        p.Tipo = TipoPercorsoFreccia.VerticaleDiretta;
                        p.Corsia1 = corsia;
                    }
                    else
                    {
                        // Porte sfalsate sullo stesso asse: piccolo raccordo ortogonale in corsia.
                        p.Tipo = TipoPercorsoFreccia.OrizzontaleSingolaCorsia;
                        p.Corsia1 = corsia;
                        segmentiCorsia[corsia].Add(new SegmentoCorsia(
                            p, IsPrimo: true,
                            Math.Min(p.StartX, p.EndX), Math.Max(p.StartX, p.EndX),
                            PrioritaSameRow: false));
                    }
                }
                else if (dr == 1)
                {
                    // Righe adiacenti, colonne diverse: una corsia orizzontale fra le due righe.
                    p.Tipo = TipoPercorsoFreccia.OrizzontaleSingolaCorsia;
                    p.Corsia1 = Math.Min(p.RigaA, p.RigaB);
                    segmentiCorsia[p.Corsia1].Add(new SegmentoCorsia(
                        p, IsPrimo: true,
                        Math.Min(p.StartX, p.EndX), Math.Max(p.StartX, p.EndX),
                        PrioritaSameRow: false));
                }
                else
                {
                    // Salto di >= 2 righe: controlla se la discesa/salita dritta nella stessa colonna e' libera.
                    bool colonnaLibera = p.ColA == p.ColB;
                    if (colonnaLibera)
                    {
                        int rMin = Math.Min(p.RigaA, p.RigaB);
                        int rMax = Math.Max(p.RigaA, p.RigaB);
                        for (int r = rMin + 1; r < rMax; r++)
                        {
                            if (cellaOccupata.Contains((r, p.ColA)))
                            {
                                colonnaLibera = false;
                                break;
                            }
                        }
                    }

                    if (colonnaLibera && Math.Abs(p.StartX - p.EndX) < 1.5)
                    {
                        p.Tipo = TipoPercorsoFreccia.VerticaleDiretta;
                        p.Corsia1 = (Math.Min(p.RigaA, p.RigaB) + Math.Max(p.RigaA, p.RigaB)) / 2;
                        for (int r = Math.Min(p.RigaA, p.RigaB); r < Math.Max(p.RigaA, p.RigaB); r++)
                            corsiaHaVerticale[r] = true;
                    }
                    else
                    {
                        // Instradamento lungo un corridoio verticale libero tra/ai lati delle colonne.
                        p.Tipo = TipoPercorsoFreccia.LungaConCorridoio;
                        p.Corsia1 = p.ExitBottom ? p.RigaA : p.RigaA - 1;
                        p.Corsia2 = p.EnterTop ? p.RigaB - 1 : p.RigaB;
                        p.GutterIndex = ScegliGutter(p.ColA, p.ColB);
                        corsiaGutter[p.GutterIndex].Add(p);
                    }
                }
            }

            // Assegna le X dei corridoi verticali (con offset se piu' frecce usano lo stesso corridoio).
            for (int g = 0; g < 4; g++)
            {
                var lista = corsiaGutter[g];
                if (lista.Count == 0) continue;
                double passo = g is 1 or 2 ? Math.Min(5.0, (colGap - 4.0) / Math.Max(1, lista.Count))
                                           : Math.Min(5.0, (padX - 4.0) / Math.Max(1, lista.Count));
                double startOff = -0.5 * (lista.Count - 1) * passo;
                for (int i = 0; i < lista.Count; i++)
                {
                    var p = lista[i];
                    p.GutterX = gutterCenter[g] + startOff + i * passo;
                    segmentiCorsia[p.Corsia1].Add(new SegmentoCorsia(
                        p, IsPrimo: true,
                        Math.Min(p.StartX, p.GutterX), Math.Max(p.StartX, p.GutterX),
                        PrioritaSameRow: false));
                    segmentiCorsia[p.Corsia2].Add(new SegmentoCorsia(
                        p, IsPrimo: false,
                        Math.Min(p.EndX, p.GutterX), Math.Max(p.EndX, p.GutterX),
                        PrioritaSameRow: false));
                }
            }

            // 3. Interval scheduling dei binari orizzontali dentro ciascuna corsia.
            var traccePerCorsia = new int[maxRiga + 1];
            for (int r = 0; r <= maxRiga; r++)
                traccePerCorsia[r] = AssegnaBinariCorsia(segmentiCorsia[r]);

            // 4. Coordinate Y di righe e corsie.
            var rowTop = new double[maxRiga + 1];
            var laneTop = new double[maxRiga + 1];
            var laneHeight = new double[maxRiga + 1];

            double y = padYTop;
            for (int r = 0; r <= maxRiga; r++)
            {
                rowTop[r] = y;
                y += rowHeight[r];
                laneTop[r] = y;

                int numTracks = traccePerCorsia[r];
                double lh;
                if (numTracks > 0)
                    lh = 2.0 * lanePad + (numTracks - 1) * trackSpacing;
                else if (corsiaHaVerticale[r])
                    lh = 2.0 * lanePad;
                else
                    lh = r < maxRiga ? 16.0 : 0.0;

                laneHeight[r] = lh;
                y += lh;
            }
            double totalHeight = y + padYBottom;

            double YBinario(int corsia, int binario) =>
                laneTop[corsia] + lanePad + binario * trackSpacing;

            // 5. Costruzione delle polilinee finali e posizione iniziale delle pillole.
            var tracce = new List<TracciaFreccia>(piani.Count);
            var pillolePiazzate = new List<Rect>(piani.Count);

            foreach (var p in piani)
            {
                double yStart = p.ExitBottom ? rowTop[p.RigaA] + rowHeight[p.RigaA] : rowTop[p.RigaA];
                double yEnd = p.EnterTop ? rowTop[p.RigaB] : rowTop[p.RigaB] + rowHeight[p.RigaB];

                var punti = new List<Point>(6);
                Point pillAnchor;
                bool pillOrizzontale;
                double spanMin = 0, spanMax = 0;

                switch (p.Tipo)
                {
                    case TipoPercorsoFreccia.VerticaleDiretta:
                        punti.Add(new Point(p.StartX, yStart));
                        punti.Add(new Point(p.EndX, yEnd));
                        pillAnchor = new Point(
                            (p.StartX + p.EndX) * 0.5,
                            laneTop[p.Corsia1] + laneHeight[p.Corsia1] * 0.5);
                        pillOrizzontale = false;
                        spanMin = Math.Min(yStart, yEnd) + 14.0;
                        spanMax = Math.Max(yStart, yEnd) - 14.0;
                        break;

                    case TipoPercorsoFreccia.LungaConCorridoio:
                    {
                        double y1 = YBinario(p.Corsia1, p.Binario1);
                        double y2 = YBinario(p.Corsia2, p.Binario2);
                        punti.Add(new Point(p.StartX, yStart));
                        punti.Add(new Point(p.StartX, y1));
                        punti.Add(new Point(p.GutterX, y1));
                        punti.Add(new Point(p.GutterX, y2));
                        punti.Add(new Point(p.EndX, y2));
                        punti.Add(new Point(p.EndX, yEnd));

                        double len1 = Math.Abs(p.GutterX - p.StartX);
                        double len2 = Math.Abs(p.GutterX - p.EndX);
                        if (len1 >= len2 && len1 >= 32.0)
                        {
                            pillAnchor = new Point((p.StartX + p.GutterX) * 0.5, y1);
                            pillOrizzontale = true;
                            spanMin = Math.Min(p.StartX, p.GutterX) + 12.0;
                            spanMax = Math.Max(p.StartX, p.GutterX) - 12.0;
                        }
                        else if (len2 >= 32.0)
                        {
                            pillAnchor = new Point((p.EndX + p.GutterX) * 0.5, y2);
                            pillOrizzontale = true;
                            spanMin = Math.Min(p.EndX, p.GutterX) + 12.0;
                            spanMax = Math.Max(p.EndX, p.GutterX) - 12.0;
                        }
                        else
                        {
                            pillAnchor = new Point(p.GutterX, (y1 + y2) * 0.5);
                            pillOrizzontale = false;
                            spanMin = Math.Min(y1, y2) + 12.0;
                            spanMax = Math.Max(y1, y2) - 12.0;
                        }
                        break;
                    }

                    default:
                    {
                        double ym = YBinario(p.Corsia1, p.Binario1);
                        punti.Add(new Point(p.StartX, yStart));
                        punti.Add(new Point(p.StartX, ym));
                        punti.Add(new Point(p.EndX, ym));
                        punti.Add(new Point(p.EndX, yEnd));

                        pillAnchor = new Point((p.StartX + p.EndX) * 0.5, ym);
                        pillOrizzontale = true;
                        spanMin = Math.Min(p.StartX, p.EndX) + 12.0;
                        spanMax = Math.Max(p.StartX, p.EndX) - 12.0;
                        break;
                    }
                }

                // Evita sovrapposizioni tra pillole vicine spostando lungo il segmento portante.
                Size pillVisualSize = new(56, 22);
                if (_owner._pilloleVista.TryGetValue(p.Link.Id, out var pv))
                {
                    var childSize = pv.Pillola.DesiredSize;
                    if (childSize.Width > 0 && childSize.Height > 0)
                        pillVisualSize = childSize;
                }

                pillAnchor = RisolviCollisioniPillola(pillAnchor, pillVisualSize, pillOrizzontale, spanMin, spanMax, pillolePiazzate);
                pillolePiazzate.Add(new Rect(
                    pillAnchor.X - pillVisualSize.Width * 0.5,
                    pillAnchor.Y - pillVisualSize.Height * 0.5,
                    pillVisualSize.Width,
                    pillVisualSize.Height));

                tracce.Add(new TracciaFreccia(p.Link.Id, punti, pillAnchor));
            }

            return new LayoutCalcolato(width, totalHeight, boxWidth, colLeft, rowTop, rowHeight, tracce);
        }

        private static void AssegnaCoordinatePorte(
            Dictionary<string, List<PortaRichiesta>> portePerComponente,
            Dictionary<string, ComponenteArch> compPerId,
            double[] colLeft,
            double boxWidth)
        {
            foreach (var kv in portePerComponente)
            {
                if (!compPerId.TryGetValue(kv.Key, out var comp)) continue;
                var lista = kv.Value;
                int col = Math.Clamp(comp.Colonna, 0, 2);
                double cx = colLeft[col] + boxWidth * 0.5;

                lista.Sort((a, b) =>
                {
                    int c = a.SortKey.CompareTo(b.SortKey);
                    if (c != 0) return c;
                    c = a.SecondaryKey.CompareTo(b.SecondaryKey);
                    return c != 0 ? c : string.Compare(a.Piano.Link.Id, b.Piano.Link.Id, StringComparison.Ordinal);
                });

                int k = lista.Count;
                double maxSpan = Math.Min(boxWidth * 0.72, (k - 1) * 18.0);
                double x0 = cx - maxSpan * 0.5;
                double step = k > 1 ? maxSpan / (k - 1) : 0.0;

                for (int i = 0; i < k; i++)
                {
                    double x = k == 1 ? cx : x0 + i * step;
                    if (lista[i].IsStart)
                        lista[i].Piano.StartX = x;
                    else
                        lista[i].Piano.EndX = x;
                }
            }
        }

        private static int ScegliGutter(int colA, int colB)
        {
            if (colA == colB)
                return colA switch { 0 => 0, 2 => 3, _ => 1 };
            return colA < colB ? colA + 1 : colA;
        }

        private static int AssegnaBinariCorsia(List<SegmentoCorsia> segmenti)
        {
            if (segmenti.Count == 0) return 0;

            segmenti.Sort((a, b) =>
            {
                int p = a.PrioritaSameRow.CompareTo(b.PrioritaSameRow);
                if (p != 0) return -p; // le U sulla stessa riga stanno sul binario piu' alto
                int x = a.XMin.CompareTo(b.XMin);
                return x != 0 ? x : a.XMax.CompareTo(b.XMax);
            });

            var binari = new List<List<(double Min, double Max)>>();
            const double margineOrizzontale = 18.0;

            foreach (var seg in segmenti)
            {
                int assegnato = -1;
                for (int b = 0; b < binari.Count; b++)
                {
                    bool libero = true;
                    foreach (var occ in binari[b])
                    {
                        if (Math.Max(seg.XMin, occ.Min) <= Math.Min(seg.XMax, occ.Max) + margineOrizzontale)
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

        private static Point RisolviCollisioniPillola(
            Point anchor,
            Size pillSize,
            bool orizzontale,
            double spanMin,
            double spanMax,
            List<Rect> occupati)
        {
            Rect BoxAt(Point c) => new(
                c.X - pillSize.Width * 0.5 - 3.0,
                c.Y - pillSize.Height * 0.5 - 3.0,
                pillSize.Width + 6.0,
                pillSize.Height + 6.0);

            bool Libero(Point c)
            {
                var r = BoxAt(c);
                foreach (var occ in occupati)
                {
                    if (r.Intersects(occ))
                        return false;
                }
                return true;
            }

            if (Libero(anchor)) return anchor;

            // Prova piccoli scostamenti alternati lungo il segmento portante della freccia.
            if (spanMax > spanMin)
            {
                double step = orizzontale ? 14.0 : 12.0;
                for (int k = 1; k <= 6; k++)
                {
                    foreach (int dir in new[] { 1, -1 })
                    {
                        double offset = dir * k * step;
                        var cand = orizzontale
                            ? new Point(Math.Clamp(anchor.X + offset, spanMin, spanMax), anchor.Y)
                            : new Point(anchor.X, Math.Clamp(anchor.Y + offset, spanMin, spanMax));
                        if (Libero(cand)) return cand;
                    }
                }
            }

            return anchor;
        }
    }

    // ------------------------------------------------------------------ TIPI INTERNI DI SUPPORTO

    private sealed class ComponenteVista
    {
        public string Id { get; }
        public Border Root { get; }
        public TextBlock NomeText { get; }
        public TextBlock? DettaglioText { get; }
        public Border? IstanzeBadge { get; }
        public TextBlock? IstanzeText { get; }
        public Border? PubblicoBadge { get; set; }
        public TextBlock? PubblicoText { get; set; }
        public bool SingolaIstanza { get; }
        public Border NumeroBadge { get; }
        public TextBlock NumeroText { get; }
        public bool InHover { get; set; }

        public ComponenteVista(
            string id,
            Border root,
            TextBlock nomeText,
            TextBlock? dettaglioText,
            Border? istanzeBadge,
            TextBlock? istanzeText,
            bool singolaIstanza,
            Border numeroBadge,
            TextBlock numeroText)
        {
            Id = id;
            Root = root;
            NomeText = nomeText;
            DettaglioText = dettaglioText;
            IstanzeBadge = istanzeBadge;
            IstanzeText = istanzeText;
            SingolaIstanza = singolaIstanza;
            NumeroBadge = numeroBadge;
            NumeroText = numeroText;
        }
    }

    private sealed class PillolaVista
    {
        public string Id { get; }
        public Border HitTarget { get; }
        public Border Pillola { get; }
        public TextBlock Testo { get; }
        public bool InHover { get; set; }

        public PillolaVista(string id, Border hitTarget, Border pillola, TextBlock testo)
        {
            Id = id;
            HitTarget = hitTarget;
            Pillola = pillola;
            Testo = testo;
        }
    }

    private sealed record TracciaFreccia(string Id, IReadOnlyList<Point> Punti, Point CentroPillola);

    private sealed record LayoutCalcolato(
        double Width,
        double TotalHeight,
        double BoxWidth,
        double[] ColLeft,
        double[] RowTop,
        double[] RowHeight,
        IReadOnlyList<TracciaFreccia> Tracce);

    private enum TipoPercorsoFreccia
    {
        VerticaleDiretta,
        OrizzontaleSingolaCorsia,
        LungaConCorridoio
    }

    private sealed class PianoFreccia
    {
        public CollegamentoArch Link { get; }
        public ComponenteArch Da { get; }
        public ComponenteArch A { get; }
        public int RigaA { get; }
        public int ColA { get; }
        public int RigaB { get; }
        public int ColB { get; }
        public bool ExitBottom { get; }
        public bool EnterTop { get; }

        public TipoPercorsoFreccia Tipo { get; set; }
        public double StartX { get; set; }
        public double EndX { get; set; }
        public int Corsia1 { get; set; }
        public int Corsia2 { get; set; }
        public int Binario1 { get; set; }
        public int Binario2 { get; set; }
        public int GutterIndex { get; set; }
        public double GutterX { get; set; }

        public PianoFreccia(
            CollegamentoArch link,
            ComponenteArch da,
            ComponenteArch a,
            int rigaA,
            int colA,
            int rigaB,
            int colB,
            bool exitBottom,
            bool enterTop)
        {
            Link = link;
            Da = da;
            A = a;
            RigaA = rigaA;
            ColA = colA;
            RigaB = rigaB;
            ColB = colB;
            ExitBottom = exitBottom;
            EnterTop = enterTop;
        }
    }

    private sealed record PortaRichiesta(PianoFreccia Piano, bool IsStart, double SortKey, int SecondaryKey);

    private sealed record SegmentoCorsia(PianoFreccia Piano, bool IsPrimo, double XMin, double XMax, bool PrioritaSameRow);
}
