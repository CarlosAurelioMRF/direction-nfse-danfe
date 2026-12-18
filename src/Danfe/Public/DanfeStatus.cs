namespace Direction.NFSe.Danfe;

public enum DanfeStatus
{
    Autorizada,
    Cancelada,
    Substituida,

    /// <summary>
    /// Pré-visualização de uma NFS-e que ainda não foi emitida: o documento sai com a marca d'água
    /// "PRÉ-VISUALIZAÇÃO", o aviso de que não tem valor fiscal nem validade jurídica, e sem a chave de
    /// acesso, o número da NFS-e e o QR Code (que só existem depois da emissão).
    /// </summary>
    Previa
}
