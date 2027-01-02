using Rask.Core.Live;
using Rask.Server.DataMode;

namespace Rask.Server.Tests.DataMode;

/// <summary>The names the page's data client writes are the ones the server reads.</summary>
public sealed class DataModeWireTests
{
    [Fact]
    public void The_page_proof_the_client_echoes_is_the_header_Rasks_own_endpoints_read()
    {
        var client = DataModeWire.ProofHeader;

        var server = DataChannel.ProofHeader;

        Assert.Equal(client, server);
    }

    [Fact]
    public void The_stream_headers_the_client_sends_are_the_ones_the_server_reads()
    {
        var client = (DataModeWire.ModeHeader, DataModeWire.SessionHeader, DataModeWire.ContractHeader, DataModeWire.LimitHeader);

        var server = (DataChannel.ModeHeader, DataChannel.SessionHeader, DataChannel.ContractHeader, DataChannel.LimitHeader);

        Assert.Equal(client, server);
    }
}
