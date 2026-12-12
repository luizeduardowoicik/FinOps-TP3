# Diagrama do banco — FinOps Pro

Cardinalidades: `||--||` 1:1 · `||--o|` 1:0..1 · `||--o{` 1:N · N:N por tabela de junção.
O GitHub renderiza este diagrama Mermaid automaticamente.

```mermaid
erDiagram
    Departamentos ||--o{
        Usuarios : "lota"
    Departamentos ||--o{
        CentrosCusto : "possui"
    Usuarios ||--o| ContasBancarias : "1:1 conta p/ reembolso"
    Usuarios ||--o{
        UsuarioPerfis : ""
    Perfis ||--o{
        UsuarioPerfis : "N:N"
    Usuarios ||--o{
        Viagens : "solicita"
    Usuarios ||--o{
        Adiantamentos : "solicita"
    Usuarios ||--o{
        PrestacoesContas : "solicita"
    Usuarios ||--o{
        Aprovacoes : "decide"
    Usuarios ||--o{
        Pagamentos : "colaborador"
    Usuarios ||--o{
        HistoricoStatus : "autor"

    Moedas ||--o{
        CotacoesCambio : "cotada em"
    Moedas ||--o{
        Adiantamentos : ""
    Moedas ||--o{
        Despesas : ""
    CotacoesCambio |o--o{
        Adiantamentos : "taxa usada"
    CotacoesCambio |o--o{
        Despesas : "taxa usada"

    Viagens |o--o{
        Adiantamentos : ""
    Viagens |o--o{
        PrestacoesContas : ""
    Adiantamentos |o--o| PrestacoesContas : "1:1 opcional (FK única)"
    Adiantamentos |o--o{
        Aprovacoes : ""
    Adiantamentos |o--o{
        Pagamentos : ""
    PrestacoesContas ||--o{
        Despesas : "compõe (cascade)"
    PrestacoesContas |o--o{
        Aprovacoes : ""
    PrestacoesContas |o--o{
        Pagamentos : "acerto"

    CategoriasDespesa ||--o{
        PoliticasDespesa : "vigências"
    CategoriasDespesa ||--o{
        Despesas : ""
    CentrosCusto ||--o{
        Despesas : ""
    Despesas ||--o| Comprovantes : "1:1 (TPH NotaFiscal/Recibo)"
    Despesas ||--o{
        DespesaTag : ""
    Tags ||--o{
        DespesaTag : "N:N"

    Usuarios {
        int Id PK
        string Nome
        string Email UK
        string SenhaHash
        bool Ativo
        int DepartamentoId FK
    }
    Perfis {
        int Id PK
        string Nome UK
    }
    UsuarioPerfis {
        int UsuarioId PK,FK
        int PerfilId PK,FK
        datetime AtribuidoEm
    }
    Departamentos {
        int Id PK
        string Nome
        string Sigla UK
    }
    CentrosCusto {
        int Id PK
        string Codigo UK
        string Nome
        int DepartamentoId FK
    }
    ContasBancarias {
        int Id PK
        int UsuarioId FK,UK
        string Banco
        string Agencia
        string Conta
    }
    Moedas {
        int Id PK
        char3 Codigo UK
        string Nome
    }
    CotacoesCambio {
        int Id PK
        int MoedaId FK
        date DataSolicitada
        date DataCotacao
        decimal CotacaoCompra
        decimal CotacaoVenda
        string Origem
        string Regra
        string DescricaoRegra
        datetime ConsultadoEm
    }
    Feriados {
        int Id PK
        date Data UK
        string Nome
    }
    CategoriasDespesa {
        int Id PK
        string Nome UK
        bool Ativa
    }
    PoliticasDespesa {
        int Id PK
        int CategoriaDespesaId FK
        decimal LimitePorItemBrl
        decimal ComprovanteObrigatorioAcimaBrl
        date VigenteDesde
    }
    Tags {
        int Id PK
        string Nome UK
    }
    Viagens {
        int Id PK
        int SolicitanteId FK
        string Titulo
        char2 Pais
        date DataInicio
        date DataFim
    }
    Adiantamentos {
        int Id PK
        string Codigo UK
        int SolicitanteId FK
        int ViagemId FK
        int MoedaId FK
        decimal ValorSolicitado
        string Status
        int CotacaoCambioId FK
        decimal TaxaAplicada
        date DataTaxa
        decimal ValorBrl
        date DataLimitePrestacao
    }
    PrestacoesContas {
        int Id PK
        string Codigo UK
        int SolicitanteId FK
        int AdiantamentoId FK,UK
        int ViagemId FK
        string Status
        decimal TotalDespesasBrl
        decimal ValorAdiantadoBrl
        decimal SaldoBrl
    }
    Despesas {
        int Id PK
        int PrestacaoContasId FK
        int CategoriaDespesaId FK
        int CentroCustoId FK
        int MoedaId FK
        int CotacaoCambioId FK
        date DataDespesa
        decimal ValorOriginal
        decimal TaxaAplicada
        date DataTaxa
        string RegraCambio
        decimal ValorBrl
        bool ForaDaPolitica
    }
    Comprovantes {
        int Id PK
        int DespesaId FK,UK
        string Tipo "discriminador"
        string NumeroDocumento
        decimal ValorDocumento
        string ChaveAcesso "NotaFiscal"
        string CnpjEmitente "NotaFiscal"
        string NomePrestador "Recibo"
        char2 PaisEmissao "Recibo"
    }
    DespesaTag {
        int DespesasId PK,FK
        int TagsId PK,FK
    }
    Aprovacoes {
        int Id PK
        string TipoDocumento
        int AdiantamentoId FK
        int PrestacaoContasId FK
        int AprovadorId FK
        string Decisao
    }
    Pagamentos {
        int Id PK
        string Tipo
        string Status
        int AdiantamentoId FK
        int PrestacaoContasId FK
        int ColaboradorId FK
        decimal ValorBrl
        date DataVencimento
        date DataLiquidacao
    }
    HistoricoStatus {
        int Id PK
        string Entidade
        int EntidadeId
        string StatusAnterior
        string StatusNovo
        int UsuarioId FK
    }
```

**Restrições de destaque**
- `CK_Aprovacoes_Documento` e `CK_Pagamentos_Origem`: exatamente um entre `AdiantamentoId` e `PrestacaoContasId`.
- Índice único `(MoedaId, DataSolicitada)` em `CotacoesCambio` (uma cotação por moeda/data, que também serve de cache).
- Índice único filtrado em `PrestacoesContas.AdiantamentoId` (relação 1:1 opcional).
- Exclusão em cascata só nas composições (Prestação→Despesas→Comprovante, Usuário→Conta/Perfis, Categoria→Políticas, junção de Tags). Todas as outras FKs usam `Restrict`.
