#region Using declarations
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Xml.Serialization;
using NinjaTrader.Cbi;
using NinjaTrader.Gui;
using NinjaTrader.Gui.Chart;
using NinjaTrader.Gui.SuperDom;
using NinjaTrader.Gui.Tools;
using NinjaTrader.Data;
using NinjaTrader.NinjaScript;
using NinjaTrader.Core.FloatingPoint;
using NinjaTrader.NinjaScript.Indicators;
using NinjaTrader.NinjaScript.DrawingTools;
#endregion

//
// FLOW_HFT_REVERSAL - Estratégia de Reversão de Fluxo para Micro Nasdaq (MNQ)
// Plataforma: NinjaTrader 8
// Fuso horário: BRT (UTC-3) — NinjaTrader configurado com fuso horário local
// Abertura NYSE: 09:30 ET = 11:30 BRT
//
// Lógica:
//   - Aguarda a primeira vela de 5min fechar após 11:30 BRT
//   - Entra Long se vela de alta / Short se vela de baixa — 2 contratos
//   - SetStopLoss  : 80 ticks  → stop real enviado ao broker
//   - SetProfitTarget "_P": 30 ticks  (contrato parcial)
//   - SetProfitTarget "_T": 200 ticks (contrato alvo)
//   - Ao ser stopado: reabre posição na direção oposta (reversão de fluxo)
//     com os mesmos parâmetros, até que o alvo seja atingido no dia
//

namespace NinjaTrader.NinjaScript.Strategies
{
    public class FLOW_HFT_REVERSAL : Strategy
    {
        // ─── Parâmetros configuráveis ───────────────────────────────────────────────
        private int  _contracts        = 2;
        private int  _partialContracts = 1;
        private int  _partialTicks    = 30;
        private int  _targetTicks   = 200;
        private int  _stopLossTicks = 80;

        // ─── Controle de estado interno ─────────────────────────────────────────────
        private bool _firstBarDone       = false;
        private bool _targetHit          = false;
        private bool _pendingReversal    = false;  // reversão agendada
        private int  _reversalDirection  = 0;      // +1 Long, -1 Short
        private int  _stopFillCount      = 0;      // contratos stopados no ciclo atual
        private int  _activeContracts    = 0;      // contratos abertos no ciclo atual
        private int  _currentDirection   = 0;      // +1 Long ativo, -1 Short ativo, 0 flat
        private int    _reversalCount     = 0;      // número de reversões no dia
        private double _dailyRealizedPnl  = 0;      // PnL realizado do dia (moeda)
        private double _lastEntryPrice    = 0;      // preço da última entrada
        private double _trailExtreme      = 0;      // preço extremo para trailing (high/low)
        private double _currentStopPrice  = 0;      // preço atual do stop (trailing)
        private bool   _drawDownHit       = false;   // máximo drawdown atingido
        private bool   _maxProfitHit      = false;   // meta de ganho diário atingida

        // ─── Cumulative Delta (decisão antecipada da 1ª vela) ─────────────────────
        private bool   _decisionMade      = false;   // decisão de direção tomada
        private int    _firstBarDirection  = 0;       // direção decidida: +1 Long, -1 Short
        private double _barDelta          = 0;        // cumulative delta da barra atual
        private long   _barVolume         = 0;        // volume acumulado na barra

        // ─── Filtro ADX (consolidação) ─────────────────────────────────────────────
        private bool _enableADXFilter    = true;      // habilita filtro ADX
        private int  _adxPeriod          = 14;        // período do ADX
        private int  _adxThreshold       = 25;        // limiar: ADX >= threshold = tendência
        private ADX  _adxIndicator;                   // referência ao indicador nativo

        // ─── Parâmetros do Trailing Stop ───────────────────────────────────────────
        private bool _enableTrailingStop = true;     // habilita trailing stop (false = breakeven após parcial)
        private int  _trailProfitTrigger = 4;       // ticks de lucro para ativar trailing
        private int  _trailFrequency     = 4;       // frequência de ajuste em ticks
        private double _maxDrawDown       = 120;     // drawdown máximo em dólares
        private double _maxProfit         = 120;     // meta de ganho diário em dólares

        // Horário NYSE em BRT: 09:30 ET = 11:30 BRT
        private readonly TimeSpan _openBRT  = new TimeSpan(11, 30, 0);
        private readonly TimeSpan _closeBRT = new TimeSpan(17, 55, 0);

        // Sufixos dos sinais de entrada — usados para vincular SetProfitTarget por sinal
        private const string SFX_PARTIAL = "_P";  // contrato parcial  (+30 ticks)
        private const string SFX_TARGET  = "_T";  // contrato alvo     (+200 ticks)
        private const string LONG_BASE   = "LE";
        private const string SHORT_BASE  = "SE";

        protected override void OnStateChange()
        {
            if (State == State.SetDefaults)
            {
                Description                                = "Estratégia de Reversão de Fluxo HFT para Micro Nasdaq (MNQ)";
                Name                                       = "FLOW_HFT_REVERSAL";
                Calculate                                  = Calculate.OnEachTick;
                EntriesPerDirection                        = 2;
                EntryHandling                              = EntryHandling.AllEntries;
                IsExitOnSessionCloseStrategy               = true;
                ExitOnSessionCloseSeconds                  = 30;
                IsFillLimitOnTouch                         = false;
                MaximumBarsLookBack                        = MaximumBarsLookBack.TwoHundredFiftySix;
                OrderFillResolution                        = OrderFillResolution.Standard;
                Slippage                                   = 0;
                StartBehavior                              = StartBehavior.WaitUntilFlat;
                TimeInForce                                = TimeInForce.Gtc;
                TraceOrders                                = true;
                RealtimeErrorHandling                      = RealtimeErrorHandling.StopCancelClose;
                StopTargetHandling                         = StopTargetHandling.PerEntryExecution;
                BarsRequiredToTrade                        = 1;
                IsInstantiatedOnEachOptimizationIteration  = true;

                Contracts        = 2;
                PartialContracts = 1;
                PartialTicks     = 30;
                TargetTicks   = 200;
                StopLossTicks = 80;

                EnableADXFilter    = true;
                ADXPeriod          = 14;
                ADXThreshold       = 25;

                EnableTrailingStop = true;
                TrailProfitTrigger = 4;
                TrailFrequency     = 4;
                MaxDrawDown        = 150;
            }
            else if (State == State.Configure)
            {
                // ── Stop Loss: 80 ticks — enviado como ordem real ao broker ──────────
                SetStopLoss(CalculationMode.Ticks, StopLossTicks);

                // ── Alvo parcial: 30 ticks — vinculado ao sinal "_P" (1 contrato) ────
                SetProfitTarget(LONG_BASE  + SFX_PARTIAL, CalculationMode.Ticks, PartialTicks);
                SetProfitTarget(SHORT_BASE + SFX_PARTIAL, CalculationMode.Ticks, PartialTicks);

                // ── Alvo final: 200 ticks — vinculado ao sinal "_T" (1 contrato) ─────
                SetProfitTarget(LONG_BASE  + SFX_TARGET,  CalculationMode.Ticks, TargetTicks);
                SetProfitTarget(SHORT_BASE + SFX_TARGET,  CalculationMode.Ticks, TargetTicks);

                // ── Série tick para cálculo de Cumulative Delta ──────────────────────
                AddDataSeries(BarsPeriodType.Tick, 1);

                // ── Indicador ADX para filtro de consolidação ────────────────────────
                _adxIndicator = ADX(ADXPeriod);
            }
        }

        protected override void OnBarUpdate()
        {
            // ── Tick data: acumula Cumulative Delta para decisão da 1ª vela ─────────
            if (BarsInProgress == 1)
            {
                ProcessTickDelta();
                return;
            }

            if (BarsInProgress != 0)
                return;

            // Reseta estado diário
            if (Bars.IsFirstBarOfSession)
            {
                _firstBarDone      = false;
                _targetHit         = false;
                _pendingReversal   = false;
                _reversalDirection = 0;
                _stopFillCount     = 0;
                _activeContracts   = 0;
                _currentDirection  = 0;
                _reversalCount     = 0;
                _dailyRealizedPnl  = 0;
                _lastEntryPrice    = 0;
                _trailExtreme      = 0;
                _currentStopPrice  = 0;
                _drawDownHit       = false;
                _maxProfitHit      = false;
                _decisionMade      = false;
                _firstBarDirection = 0;
                _barDelta          = 0;
                _barVolume         = 0;
            }

            UpdateChartDisplay();

            if (_targetHit || _drawDownHit || _maxProfitHit)
                return;

            // ── Verifica Max DrawDown ────────────────────────────────────────────────
            {
                double unrealized = 0;
                if (Position.MarketPosition != MarketPosition.Flat)
                    unrealized = Position.GetUnrealizedProfitLoss(PerformanceUnit.Currency, Close[0]);
                double totalPnl = _dailyRealizedPnl + unrealized;

                if (totalPnl <= -MaxDrawDown)
                {
                    _drawDownHit = true;
                    Print($"[FLOW_HFT] MAX DRAWDOWN atingido! PnL={totalPnl:F2}  Limite=-{MaxDrawDown:F2}");

                    if (Position.MarketPosition == MarketPosition.Long)
                    {
                        ExitLong("DD_EXIT_P", LONG_BASE + SFX_PARTIAL);
                        ExitLong("DD_EXIT_T", LONG_BASE + SFX_TARGET);
                    }
                    else if (Position.MarketPosition == MarketPosition.Short)
                    {
                        ExitShort("DD_EXIT_P", SHORT_BASE + SFX_PARTIAL);
                        ExitShort("DD_EXIT_T", SHORT_BASE + SFX_TARGET);
                    }

                    _currentDirection  = 0;
                    _pendingReversal   = false;
                    return;
                }

                // ── Verifica Max Profit (meta diária) ──────────────────────────────────
                if (totalPnl >= MaxProfit)
                {
                    _maxProfitHit = true;
                    Print($"[FLOW_HFT] META DIÁRIA atingida! PnL={totalPnl:F2}  Meta={MaxProfit:F2}");

                    if (Position.MarketPosition == MarketPosition.Long)
                    {
                        ExitLong("MP_EXIT_P", LONG_BASE + SFX_PARTIAL);
                        ExitLong("MP_EXIT_T", LONG_BASE + SFX_TARGET);
                    }
                    else if (Position.MarketPosition == MarketPosition.Short)
                    {
                        ExitShort("MP_EXIT_P", SHORT_BASE + SFX_PARTIAL);
                        ExitShort("MP_EXIT_T", SHORT_BASE + SFX_TARGET);
                    }

                    _currentDirection  = 0;
                    _pendingReversal   = false;
                    return;
                }
            }

            TimeSpan now = Time[0].TimeOfDay;

            if (now < _openBRT || now >= _closeBRT)
                return;

            // ── Executa reversão pendente sinalizada pelo OnExecutionUpdate ───────────
            if (_pendingReversal)
            {
                _pendingReversal = false;
                _reversalCount++;
                if (_reversalDirection == 1)
                    OpenLong();
                else if (_reversalDirection == -1)
                    OpenShort();
                return;
            }

            // ── Fase 1: decisão antecipada via Cumulative Delta ─────────────────────
            // Decisão tomada 10s antes do candle fechar (via ProcessTickDelta)
            // Execução no 1º tick do próximo candle de 5min
            //
            if (!_firstBarDone)
            {
                if (!_decisionMade)
                    return;  // aguardando decisão do ProcessTickDelta

                // Aguarda primeiro tick do próximo candle para executar
                if (!IsFirstTickOfBar || CurrentBar < 1 || Time[1].TimeOfDay <= _openBRT)
                    return;

                _firstBarDone = true;

                // ── Filtro ADX: se habilitado e ADX < threshold, mercado consolidado → não opera ──
                double adxValue = _adxIndicator[0];
                if (EnableADXFilter && adxValue < ADXThreshold)
                {
                    Print($"[FLOW_HFT] ADX={adxValue:F1} < {ADXThreshold} — mercado consolidado, aguardando próxima vela. (Delta={_barDelta:F0}  Vol={_barVolume})");
                    _firstBarDone  = false;
                    _decisionMade  = false;
                    _barDelta      = 0;
                    _barVolume     = 0;
                    return;
                }

                if (_firstBarDirection == 1)
                {
                    Print($"[FLOW_HFT] Sinal COMPRA (Delta={_barDelta:F0}  Vol={_barVolume}  ADX={adxValue:F1})");
                    OpenLong();
                }
                else if (_firstBarDirection == -1)
                {
                    Print($"[FLOW_HFT] Sinal VENDA (Delta={_barDelta:F0}  Vol={_barVolume}  ADX={adxValue:F1})");
                    OpenShort();
                }
                else
                {
                    Print($"[FLOW_HFT] Delta neutro — aguardando próxima vela. (Delta={_barDelta:F0}  Vol={_barVolume}  ADX={adxValue:F1})");
                    _firstBarDone  = false;
                    _decisionMade  = false;
                    _barDelta      = 0;
                    _barVolume     = 0;
                }
            }

            // ── Trailing Stop / Breakeven ──────────────────────────────────────────
            if (EnableTrailingStop)
                UpdateTrailingStop();
        }

        // ─── Painel de informações no gráfico ─────────────────────────────────────────
        private void UpdateChartDisplay()
        {
            if (CurrentBar < 1) return;

            string status;
            Brush  textColor;

            if (_targetHit)
            {
                status    = "ALVO ATINGIDO";
                textColor = Brushes.Gold;
            }
            else if (_drawDownHit)
            {
                status    = "MAX DRAWDOWN";
                textColor = Brushes.Red;
            }
            else if (_maxProfitHit)
            {
                status    = "META ATINGIDA";
                textColor = Brushes.Gold;
            }
            else if (_currentDirection == 1)
            {
                status    = "LONG";
                textColor = Brushes.LimeGreen;
            }
            else if (_currentDirection == -1)
            {
                status    = "SHORT";
                textColor = Brushes.OrangeRed;
            }
            else if (_pendingReversal)
            {
                status    = "REVERTENDO...";
                textColor = Brushes.Yellow;
            }
            else if (!_firstBarDone)
            {
                status    = _barDelta != 0
                    ? string.Format("ANALISANDO (D:{0:F0})", _barDelta)
                    : "AGUARDANDO 1a VELA";
                textColor = Brushes.Gray;
            }
            else
            {
                status    = "FLAT";
                textColor = Brushes.White;
            }

            double unrealizedPnl = 0;
            if (Position.MarketPosition != MarketPosition.Flat)
                unrealizedPnl = Position.GetUnrealizedProfitLoss(PerformanceUnit.Currency, Close[0]);

            double totalPnl = _dailyRealizedPnl + unrealizedPnl;

            string entry = _lastEntryPrice > 0 ? _lastEntryPrice.ToString("F2") : "---";

            string display = string.Format(
                "=== FLOW HFT REVERSAL ===\n" +
                " Status:     {0}\n" +
                " Contratos:  {1}\n" +
                " Entrada:    {2}\n" +
                " Reversoes:  {3}\n" +
                "-------------------------\n" +
                " PnL Real.:  {4}\n" +
                " PnL Aberto: {5}\n" +
                " PnL Total:  {6}\n" +
                "-------------------------\n" +
                " SL Mode:    {13}\n" +
                " Trail SL:   {10}\n" +
                " Max DD:     ${11:N0}\n" +
                " Delta:      {12}\n" +
                " ADX:        {14}\n" +
                " SL:{7}t  Parcial:{8}t  Alvo:{9}t",
                status,
                _activeContracts,
                entry,
                _reversalCount,
                FormatPnl(_dailyRealizedPnl),
                FormatPnl(unrealizedPnl),
                FormatPnl(totalPnl),
                StopLossTicks,
                PartialTicks,
                TargetTicks,
                _currentStopPrice > 0 ? _currentStopPrice.ToString("F2") : "---",
                MaxDrawDown,
                _barDelta != 0 ? _barDelta.ToString("F0") : "---",
                EnableTrailingStop ? "TRAILING" : "BREAKEVEN",
                EnableADXFilter && _adxIndicator != null && CurrentBar > ADXPeriod ? string.Format("{0:F1} ({1})", _adxIndicator[0], _adxIndicator[0] >= ADXThreshold ? "TEND" : "CONS") : "OFF"
            );

            Draw.TextFixed(this, "FlowHUD", display, TextPosition.TopLeft,
                textColor, new SimpleFont("Consolas", 11),
                Brushes.Transparent, Brushes.Black, 80);
        }

        private string FormatPnl(double value)
        {
            string sign = value >= 0 ? "+" : "-";
            return string.Format("{0}${1:N2}", sign, Math.Abs(value));
        }

        // ─── Cumulative Delta: acumula delta tick-a-tick e decide 10s antes do close ─
        private void ProcessTickDelta()
        {
            if (_firstBarDone || _decisionMade || _targetHit || _drawDownHit)
                return;

            if (CurrentBars[1] < 1)
                return;

            DateTime tickDt    = Times[1][0];
            TimeSpan tickTime  = tickDt.TimeOfDay;

            // Só acumula após abertura do mercado
            if (tickTime < _openBRT)
                return;

            // Acumula delta: compara preço do tick atual com anterior
            double tickPrice = Closes[1][0];
            double prevPrice = Closes[1][1];
            long   vol       = (long)Volumes[1][0];

            if (tickPrice > prevPrice)
                _barDelta += vol;   // uptick → pressão compradora
            else if (tickPrice < prevPrice)
                _barDelta -= vol;   // downtick → pressão vendedora

            _barVolume += vol;

            // Calcula o horário de fechamento do candle de 5min atual
            int minuteOfDay     = tickDt.Hour * 60 + tickDt.Minute;
            int barCloseMinute  = ((minuteOfDay / 5) + 1) * 5;
            TimeSpan barClose   = TimeSpan.FromMinutes(barCloseMinute);
            TimeSpan decisionAt = barClose - TimeSpan.FromSeconds(10);

            // 10 segundos antes do candle fechar → toma decisão
            if (tickTime >= decisionAt)
            {
                _decisionMade = true;

                if (_barDelta > 0)
                    _firstBarDirection = 1;
                else if (_barDelta < 0)
                    _firstBarDirection = -1;
                else
                    _firstBarDirection = 0;

                Print($"[FLOW_HFT] Decisão antecipada @ {tickTime:hh\\:mm\\:ss} — Delta={_barDelta:F0}  Vol={_barVolume}  → {(_firstBarDirection == 1 ? "COMPRA" : _firstBarDirection == -1 ? "VENDA" : "NEUTRO")}");
            }
        }

        // ─── Trailing Stop: ajusta stop dinamicamente após profit trigger ────────────
        private void UpdateTrailingStop()
        {
            if (_currentDirection == 0 || _lastEntryPrice <= 0 || _activeContracts <= 0)
                return;

            double currentPrice = Close[0];
            double tickSz       = TickSize;

            if (_currentDirection == 1) // Long
            {
                if (currentPrice > _trailExtreme || _trailExtreme == 0)
                    _trailExtreme = currentPrice;

                double profitTicks = (_trailExtreme - _lastEntryPrice) / tickSz;

                if (profitTicks >= TrailProfitTrigger)
                {
                    int    totalSteps = (int)(profitTicks / TrailFrequency);
                    double initialStop = _lastEntryPrice - StopLossTicks * tickSz;
                    double newStop     = initialStop + totalSteps * TrailFrequency * tickSz;

                    // Sell stop DEVE ficar abaixo do preço atual
                    if (newStop >= currentPrice)
                        return;

                    if (_currentStopPrice == 0 || newStop > _currentStopPrice)
                    {
                        _currentStopPrice = newStop;
                        SetStopLoss(CalculationMode.Price, _currentStopPrice);

                        Print($"[FLOW_HFT] Trail Stop -> {_currentStopPrice:F2}  (high={_trailExtreme:F2}  +{profitTicks:F0}t)");
                    }
                }
            }
            else if (_currentDirection == -1) // Short
            {
                if (currentPrice < _trailExtreme || _trailExtreme == 0)
                    _trailExtreme = currentPrice;

                double profitTicks = (_lastEntryPrice - _trailExtreme) / tickSz;

                if (profitTicks >= TrailProfitTrigger)
                {
                    int    totalSteps = (int)(profitTicks / TrailFrequency);
                    double initialStop = _lastEntryPrice + StopLossTicks * tickSz;
                    double newStop     = initialStop - totalSteps * TrailFrequency * tickSz;

                    // Buy stop DEVE ficar acima do preço atual
                    if (newStop <= currentPrice)
                        return;

                    if (_currentStopPrice == 0 || newStop < _currentStopPrice)
                    {
                        _currentStopPrice = newStop;
                        SetStopLoss(CalculationMode.Price, _currentStopPrice);

                        Print($"[FLOW_HFT] Trail Stop -> {_currentStopPrice:F2}  (low={_trailExtreme:F2}  +{profitTicks:F0}t)");
                    }
                }
            }
        }

        // ─── Abre Long: 2 entradas separadas para vincular alvos distintos ────────────
        private void OpenLong()
        {
            _stopFillCount    = 0;
            _activeContracts  = Contracts;
            _currentDirection = 1;
            _lastEntryPrice   = 0;
            _trailExtreme     = 0;
            _currentStopPrice = 0;
            SetStopLoss(CalculationMode.Ticks, StopLossTicks);  // Reset modo Ticks (limpa cache Price)
            EnterLong(PartialContracts, LONG_BASE + SFX_PARTIAL);              // parcial  → alvo 30 ticks
            EnterLong(Contracts - PartialContracts, LONG_BASE + SFX_TARGET);   // alvo     → alvo 200 ticks
            Print($"[FLOW_HFT] EnterLong {Contracts} contratos (LE_P={PartialContracts} + LE_T={Contracts - PartialContracts})");
        }

        // ─── Abre Short: 2 entradas separadas para vincular alvos distintos ───────────
        private void OpenShort()
        {
            _stopFillCount    = 0;
            _activeContracts  = Contracts;
            _currentDirection = -1;
            _lastEntryPrice   = 0;
            _trailExtreme     = 0;
            _currentStopPrice = 0;
            SetStopLoss(CalculationMode.Ticks, StopLossTicks);  // Reset modo Ticks (limpa cache Price)
            EnterShort(PartialContracts, SHORT_BASE + SFX_PARTIAL);              // parcial  → alvo 30 ticks
            EnterShort(Contracts - PartialContracts, SHORT_BASE + SFX_TARGET);   // alvo     → alvo 200 ticks
            Print($"[FLOW_HFT] EnterShort {Contracts} contratos (SE_P={PartialContracts} + SE_T={Contracts - PartialContracts})");
        }

        // ─── Log de erros em ordens ───────────────────────────────────────────────────
        protected override void OnOrderUpdate(Order order, double limitPrice, double stopPrice,
            int quantity, int filled, double averageFillPrice,
            OrderState orderState, DateTime time, ErrorCode error, string comment)
        {
            if (error != ErrorCode.NoError || orderState == OrderState.Rejected)
                Print($"[FLOW_HFT] ERRO '{order.Name}': Estado={orderState} Erro={error}");
        }

        // ─── Detecta stop preenchido e agenda reversão ────────────────────────────────
        protected override void OnExecutionUpdate(Execution execution, string executionId,
            double price, int quantity, MarketPosition marketPosition,
            string orderId, DateTime time)
        {
            if (execution.Order == null || _targetHit)
                return;

            string name   = execution.Order.Name ?? string.Empty;
            bool   isFill = execution.Order.OrderState == OrderState.Filled;

            // Saídas: Sell (fecha Long) ou BuyToCover (fecha Short)
            bool isExit = isFill &&
                          (execution.Order.OrderAction == OrderAction.Sell ||
                           execution.Order.OrderAction == OrderAction.BuyToCover);

            // Entradas: Buy ou SellShort
            bool isEntry = isFill &&
                           (execution.Order.OrderAction == OrderAction.Buy ||
                            execution.Order.OrderAction == OrderAction.SellShort);

            // Log de entradas e captura preço de entrada
            if (isEntry)
            {
                if (_lastEntryPrice == 0)
                    _lastEntryPrice = price;
                Print($"[FLOW_HFT] Entrada: {name} @ {price:F2}  Qtd={quantity}");
            }

            if (!isExit)
                return;

            // ── Calcula PnL realizado para esta saída ───────────────────────────────────
            if (_lastEntryPrice > 0 && _currentDirection != 0)
            {
                double pnl = _currentDirection * (price - _lastEntryPrice)
                             * Instrument.MasterInstrument.PointValue * quantity;
                _dailyRealizedPnl += pnl;
            }

            // ── Saída por Profit Target (nome interno do NT8: "Profit target") ────────
            string nameLower = name.ToLowerInvariant();
            bool isProfitTarget = nameLower.Contains("profit");
            bool isStopFill     = nameLower.Contains("stop");

            if (isProfitTarget)
            {
                // Parcial: vinculada ao sinal _P (alvo 30 ticks)
                // Alvo final: vinculada ao sinal _T (alvo 200 ticks)
                // O NT8 usa o nome "Profit target" para ambas — distinguimos pela OCO
                // A parcial sai primeiro (30 ticks), o alvo depois (200 ticks)
                // Usamos _activeContracts para rastrear: começa em Contracts, cai na parcial
                if (_activeContracts == Contracts)
                {
                    // Primeira saída por profit = parcial
                    _activeContracts -= quantity;
                    Print($"[FLOW_HFT] Parcial @ {price:F2} Qtd={quantity}. Contratos restantes: {_activeContracts}");

                    // Breakeven: quando trailing desabilitado, move stop para preço de entrada
                    if (!EnableTrailingStop && _lastEntryPrice > 0)
                    {
                        _currentStopPrice = _lastEntryPrice;
                        SetStopLoss(CalculationMode.Price, _currentStopPrice);
                        Print($"[FLOW_HFT] BREAKEVEN ativado @ {_currentStopPrice:F2}");
                    }
                }
                else if (_activeContracts < Contracts)
                {
                    // Última saída por profit = alvo final
                    _activeContracts -= quantity;
                    _targetHit = true;
                    Print($"[FLOW_HFT] ALVO final atingido @ {price:F2} Qtd={quantity}. Encerrando operações do dia.");
                }
            }

            // ── Stop Loss preenchido → conta contratos e agenda reversão ──────────────
            if (isStopFill)
            {
                _stopFillCount++;
                Print($"[FLOW_HFT] Stop preenchido #{_stopFillCount}/{_activeContracts} @ {price:F2}  dir={_currentDirection}  mktPos={marketPosition}");

                // Reverte quando todos os contratos ativos foram stopados
                if (_stopFillCount >= _activeContracts)
                {
                    // Direção da reversão: oposta à direção atual (controlada por nós)
                    // NÃO usar marketPosition, pois após o último stop ele é Flat
                    _reversalDirection = -_currentDirection;
                    _pendingReversal   = true;
                    _stopFillCount     = 0;
                    Print($"[FLOW_HFT] Reversão agendada: {(_reversalDirection == 1 ? "LONG" : "SHORT")}");
                }
            }
        }


        // ─── Propriedades configuráveis ───────────────────────────────────────────────

        [NinjaScriptProperty]
        [Range(1, 10)]
        [Display(Name = "Contratos por Entrada", Description = "Número de contratos por entrada (padrão: 2)", Order = 1, GroupName = "Parâmetros de Operação")]
        public int Contracts
        {
            get { return _contracts; }
            set { _contracts = Math.Max(1, value); }
        }

        [NinjaScriptProperty]
        [Range(1, 50)]
        [Display(Name = "Contratos Parcial", Description = "Quantidade de contratos para saída parcial", Order = 2, GroupName = "Parâmetros de Operação")]
        public int PartialContracts
        {
            get { return _partialContracts; }
            set { _partialContracts = Math.Max(1, value); }
        }

        [NinjaScriptProperty]
        [Range(1, 500)]
        [Display(Name = "Ticks Parcial", Description = "Ticks de avanço para fechar contratos da parcial", Order = 3, GroupName = "Parâmetros de Operação")]
        public int PartialTicks
        {
            get { return _partialTicks; }
            set { _partialTicks = Math.Max(1, value); }
        }

        [NinjaScriptProperty]
        [Range(1, 2000)]
        [Display(Name = "Ticks Alvo", Description = "Ticks de avanço para fechar o contrato restante (alvo)", Order = 3, GroupName = "Parâmetros de Operação")]
        public int TargetTicks
        {
            get { return _targetTicks; }
            set { _targetTicks = Math.Max(1, value); }
        }

        [NinjaScriptProperty]
        [Range(1, 1000)]
        [Display(Name = "Ticks Stop Loss", Description = "Ticks de recuo para acionar stop e reverter posição", Order = 4, GroupName = "Parâmetros de Operação")]
        public int StopLossTicks
        {
            get { return _stopLossTicks; }
            set { _stopLossTicks = Math.Max(1, value); }
        }

        [NinjaScriptProperty]
        [Display(Name = "Habilitar Filtro ADX", Description = "Quando habilitado, só abre a 1ª entrada se ADX >= threshold (tendência). Evita operar em consolidação.", Order = 1, GroupName = "Filtro ADX")]
        public bool EnableADXFilter
        {
            get { return _enableADXFilter; }
            set { _enableADXFilter = value; }
        }

        [NinjaScriptProperty]
        [Range(2, 50)]
        [Display(Name = "Período ADX", Description = "Período do indicador ADX (padrão: 14)", Order = 2, GroupName = "Filtro ADX")]
        public int ADXPeriod
        {
            get { return _adxPeriod; }
            set { _adxPeriod = Math.Max(2, value); }
        }

        [NinjaScriptProperty]
        [Range(1, 100)]
        [Display(Name = "Limiar ADX", Description = "Valor mínimo de ADX para considerar tendência. Abaixo = consolidação (padrão: 25)", Order = 3, GroupName = "Filtro ADX")]
        public int ADXThreshold
        {
            get { return _adxThreshold; }
            set { _adxThreshold = Math.Max(1, value); }
        }

        [NinjaScriptProperty]
        [Display(Name = "Habilitar Trailing Stop", Description = "Quando habilitado usa trailing stop dinâmico. Quando desabilitado aplica breakeven após parcial.", Order = 4, GroupName = "Trailing Stop")]
        public bool EnableTrailingStop
        {
            get { return _enableTrailingStop; }
            set { _enableTrailingStop = value; }
        }

        [NinjaScriptProperty]
        [Range(1, 200)]
        [Display(Name = "Trail Profit Trigger", Description = "Ticks de lucro para ativar o trailing stop", Order = 5, GroupName = "Trailing Stop")]
        public int TrailProfitTrigger
        {
            get { return _trailProfitTrigger; }
            set { _trailProfitTrigger = Math.Max(1, value); }
        }

        [NinjaScriptProperty]
        [Range(1, 200)]
        [Display(Name = "Trail Frequency", Description = "Frequência de ajuste do trailing stop em ticks", Order = 6, GroupName = "Trailing Stop")]
        public int TrailFrequency
        {
            get { return _trailFrequency; }
            set { _trailFrequency = Math.Max(1, value); }
        }

        [NinjaScriptProperty]
        [Range(1, 10000)]
        [Display(Name = "Max DrawDown ($)", Description = "Drawdown máximo diário em dólares. Ao atingir, fecha todas as posições.", Order = 7, GroupName = "Gerenciamento de Risco")]
        public double MaxDrawDown
        {
            get { return _maxDrawDown; }
            set { _maxDrawDown = Math.Max(1, value); }
        }

        [NinjaScriptProperty]
        [Range(1, 100000)]
        [Display(Name = "Max Profit ($)", Description = "Meta de ganho diário em dólares. Ao atingir, fecha todas as posições.", Order = 8, GroupName = "Gerenciamento de Risco")]
        public double MaxProfit
        {
            get { return _maxProfit; }
            set { _maxProfit = Math.Max(1, value); }
        }
    }
}
